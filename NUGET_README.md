# MacUI.Sharp

**简体中文** · **[English](#english)** · **[在线文档 / Wiki](https://xiaobai-lethe.github.io/MacUI.Sharp/)** · **[GitHub](https://github.com/xiaobai-Lethe/MacUI.Sharp)**

![MacUI.Sharp Preview](https://raw.githubusercontent.com/xiaobai-Lethe/MacUI.Sharp/main/docs/public/images/studio-overview-light.png)

---

## 简体中文

**MacUI.Sharp** 是一个面向 **Windows（Win32）** 与 **Linux（X11 / 原生 Wayland）** 的 C# 仿 macOS 桌面 UI 框架，提供 **经典 Sequoia** 与 **macOS 26 液态玻璃（Liquid Glass）** 双视觉风格，全面支持 **`.NET Framework 4.8`** 及 **`.NET 8 / 9 / 10 / 11`**（`.NET 8–11` 支持 NativeAOT 与裁剪）。

### 核心特性

- **双风格与光学液态玻璃**：支持经典 Sequoia 与液态玻璃风格、浅色 / 深色模式及 8 种强调色，提供可选 SkSL 光学折射边缘着色器，一行 `MacConfig.SetDarkMode(true)` 同步全部窗口。
- **125+ 桌面控件与 342 套矢量图标**：覆盖窗口、侧边栏、表单校验、独立 OS 浮层、日期取色器、虚拟化表格、图表、代码编辑器、富文本 `MacRichTextBlock`、矢量画布 `MacDrawingSurface`、属性面板与系统托盘，内置可检索的 `MacIconCatalog`。
- **国际化排版与高清文字**：支持 Per-Monitor V2 高分屏、动态 DPI 缓存联动、Unicode 双向文本（BiDi）、原子化 ZWJ 彩色 Emoji、CJK 字体回退、自定义字体 `MacFontRegistry` 及 GFM Markdown。
- **高性能跨平台渲染API与媒体导出**：SkiaSharp 渲染API 内置 GPU 设备丢失自愈与安全回退（Windows：`ANGLE D3D11 → WGL → 软件渲染`；Linux：原生 Wayland / X11 `EGL → GLX → 软件渲染`），支持 `IMacVectorCanvas`、SVG、流式 APNG / GIF 及 PNG / WebP / JPEG / SVG / 多页 PDF 导出。
- **原生桌面集成**：内置 `MacDragDropManager`、`IRichClipboard`、Win32 OLE 与 Linux Xdnd / Wayland 拖拽、Win11 贴靠布局、Vista+ COM 文件对话框、Linux XDG Portal 与 D-Bus SNI 系统托盘、无边框窗口扩展能力及 `MacScreen` 多屏枚举。
- **无头自动化测试与内置 F12 开发者工具**：`MacUI.Sharp.Headless` 提供零窗口 `UseHeadless()`、`MacTestSession` 交互回放、视觉树查询与基于离屏 Skia 渲染API 的 `MacSnapshotAssert` 像素差分；应用内 `UseDevTools(MacKey.F12)` 提供实时性能 HUD、布局边界、脏矩形热力图、元素拾取器、视觉树、零反射属性面板、事件日志与无障碍树检查。
- **实战参考桌面应用（`samples/MacNotes`）**：提供基于 `MacDesktopApp`、MVVM、`MacUndoHistory`、带代码语法高亮的实时 `MacMarkdownView` 预览、自定义 OKLCH 主题、零反射 JSON 自动保存与多窗口弹出编辑的三栏仿 Apple Notes Markdown 笔记应用，并配套 5-TFM 无头 E2E 测试。

### 安装 NuGet 包（`1.0.0-beta.1`）

**推荐一键安装**（自动包含核心框架、Skia 渲染API 以及 Windows / Linux 原生桌面后端）：

```bash
dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1
```

也可按需引用各模块包、无头测试 SDK 或项目模板：

| 包名 | 用途 | 安装命令 |
| :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | **一键桌面聚合包（推荐）**：Core + Skia + Win32 + Linux | `dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1` |
| **`MacUI.Sharp`** | 核心框架、主题、布局、125+ 控件、342 矢量图标、统一封装与内置 F12 开发者工具 | `dotnet add package MacUI.Sharp --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Skia`** | SkiaSharp 渲染API、GPU 自愈、矢量绘图、国际化排版、光学液态玻璃与多格式导出 | `dotnet add package MacUI.Sharp.Skia --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Win32`** | Windows（Win32）原生窗口、Win11 贴靠布局、COM 对话框、高分屏、OLE 拖拽、IME 与托盘 | `dotnet add package MacUI.Sharp.Win32 --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Linux`** | Linux 原生 Wayland / X11 窗口、XDG Portal、D-Bus SNI 托盘、Xdnd 与输入法 | `dotnet add package MacUI.Sharp.Linux --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Headless`** | 无头 UI 测试 SDK：`UseHeadless()`、`MacTestSession`、视觉树查询与离屏 Skia 渲染API 黄金截图断言 | `dotnet add package MacUI.Sharp.Headless --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Templates`** | 官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`） | `dotnet new install MacUI.Sharp.Templates::1.0.0-beta.1` |

### 快速上手（桌面应用）

安装 `MacUI.Sharp.Desktop` 后，使用 `MacDesktopApp.Create()` 与 `[STAThread]` 即可在 JIT、Trimming 与 `PublishAot=true` 下启动跨平台桌面窗口（按 `F12` 可直接打开内置开发者工具）：

```csharp
using System;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        MacDesktopApp.Create()
            .UseTitle("Hello MacUI.Sharp")
            .UseSize(960, 640)
            .UseHighDpi(true)
            .UseTextRendering(MacTextRenderingMode.Auto)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(MacLocalization.ChineseSimplified)
            .UseDevTools(MacKey.F12)
            .UseContent(root =>
            {
                var darkSwitch = new MacSwitch(false, "深色模式");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

                var toastBtn = new MacPushButton("弹出提示", MacButtonVariant.Primary);
                toastBtn.Clicked += () => MacMessage.Success("你好，MacUI.Sharp！");

                return new MacCard("欢迎使用 MacUI.Sharp", "V1.0-BETA")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                        .AddRange(darkSwitch, toastBtn)
                }.WithMargin(24f);
            })
            .Run();
    }
}
```

### 无头自动化测试（`MacUI.Sharp.Headless`）

安装 `MacUI.Sharp.Headless` 后，无需显示服务器或操作系统窗口，即可在 Windows / Linux CI 中用 `MacTestSession` 驱动点击、键盘输入、虚拟时钟与离屏 Skia 渲染API 快照断言：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;

var nameInput = new MacTextField("请输入名称") { Name = "NameInput" };
var greeting = new MacLabel("等待输入") { Name = "GreetingLabel" };
var submitBtn = new MacPushButton("提交", MacButtonVariant.Primary) { Name = "SubmitBtn" };
submitBtn.Clicked += () => greeting.Text = $"你好，{nameInput.Text}！";

var view = new MacStackPanel(MacOrientation.Vertical, 12f)
    .AddRange(nameInput, submitBtn, greeting);

using var session = MacTestSession.Create(view, width: 640f, height: 360f);

session
    .Click(session.FindByName<MacTextField>("NameInput")!)
    .TypeText("MacUI.Sharp")
    .Click(session.FindByName<MacPushButton>("SubmitBtn")!)
    .PumpUntilIdle();

byte[] png = session.RenderToPngBytes(); // 离屏 Skia 渲染API PNG 快照
```

### 文档与链接

- 在线文档（Wiki）：<https://xiaobai-lethe.github.io/MacUI.Sharp/>
- 源码、交互 Demo 与实战参考应用（`samples/MacNotes`）：<https://github.com/xiaobai-Lethe/MacUI.Sharp>

---

## English

**MacUI.Sharp** is a cross-platform C# macOS-style desktop UI framework for **Windows (Win32)** and **Linux (X11 / Native Wayland)**, offering both **Classic Sequoia** and **macOS 26 Liquid Glass** visual styles across **`.NET Framework 4.8`** and **`.NET 8 / 9 / 10 / 11`** (with NativeAOT & trimming support on `.NET 8–11`).

### Highlights

- **Dual Visual Styles & Optical Liquid Glass**: Live switching between Classic Sequoia and macOS 26 Liquid Glass, Light / Dark mode, and 8 Apple accent colors via `MacConfig`, with an optional SkSL optical refraction rim shader.
- **125+ Controls & 342 Built-In Vector Icons**: Layouts, `MacForm` validation, OS popups (`IOsPopupWindow`), virtualized data grids, charts, code editor with ligatures, multi-span `MacRichTextBlock`, custom `MacDrawingSurface`, property grid, system tray, and searchable `MacIconCatalog`.
- **International Typography & Crisp HiDPI**: Per-Monitor V2 DPI scaling, dynamic DPI cache invalidation, Unicode BiDi (UAX #9), atomic ZWJ Emoji, CJK fallback, custom fonts (`MacFontRegistry`), and GFM Markdown.
- **Self-Healing Cross-Platform Rendering API & Export**: SkiaSharp rendering API with automatic GPU recovery and fallback (`ANGLE D3D11 → WGL → Software` on Windows; Native Wayland & X11 `EGL → GLX → Software` on Linux), full `IMacVectorCanvas`, SVG, streaming APNG / GIF, and PNG / WebP / JPEG / SVG / multi-page PDF export.
- **Native Desktop Integration**: `MacDragDropManager`, `IRichClipboard`, Win32 OLE & Linux Xdnd / Wayland drag-and-drop, Win11 Snap Layouts, Vista+ COM file dialogs, Linux XDG Portal & D-Bus SNI tray, extended borderless window capabilities, and `MacScreen` multi-monitor enumeration.
- **Headless UI Testing & Built-In F12 DevTools**: The `MacUI.Sharp.Headless` SDK provides windowless `UseHeadless()`, `MacTestSession` input & virtual clock replay, visual tree queries, and offscreen Skia rendering API `MacSnapshotAssert` pixel diffing; in-app `UseDevTools(MacKey.F12)` adds a live Performance HUD, Layout Bounds, Dirty-Rect Heatmap, Element Picker, Visual Tree, reflection-free Property Inspector, Event Log, and Accessibility Tree.
- **Real-World Reference App (`samples/MacNotes`)**: Includes a 3-pane Apple Notes-style Markdown notes studio built with `MacDesktopApp`, MVVM, `MacUndoHistory`, live syntax-highlighted `MacMarkdownView` preview, custom OKLCH themes, reflection-free JSON auto-save, multi-window pop-out, and 5-TFM headless E2E tests.

### Packages (`1.0.0-beta.1`)

**Recommended single-package install** (bundles Core, Skia Rendering API, and both Windows & Linux backends):

```bash
dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1
```

Or install modular packages, the Headless Testing SDK, or official `dotnet new` templates individually:

| Package | Description | Install |
| :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | **Single-install desktop bundle (Recommended)**: Core + Skia + Win32 + Linux | `dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1` |
| **`MacUI.Sharp`** | Core framework, themes, layouts, 125+ controls, 342 vector icons, facades & built-in F12 DevTools | `dotnet add package MacUI.Sharp --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Skia`** | SkiaSharp rendering API, GPU self-healing, vector drawing, BiDi/HarfBuzz typography, optical Liquid Glass & SVG/PDF export | `dotnet add package MacUI.Sharp.Skia --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Win32`** | Native Windows (Win32) windowing, Win11 Snap Layouts, Vista+ COM dialogs, HiDPI, OLE drag-drop, IME & tray | `dotnet add package MacUI.Sharp.Win32 --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Linux`** | Native Linux Wayland & X11 windowing, XDG Portal, D-Bus SNI tray, Xdnd & IME | `dotnet add package MacUI.Sharp.Linux --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Headless`** | Headless UI testing SDK: `UseHeadless()`, `MacTestSession`, visual tree queries & offscreen Skia rendering API golden PNG assertions | `dotnet add package MacUI.Sharp.Headless --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Templates`** | Official `dotnet new` project templates (`macui-app` / `macui-mvvm`) | `dotnet new install MacUI.Sharp.Templates::1.0.0-beta.1` |

### Quick Start (Desktop App)

After installing `MacUI.Sharp.Desktop`, launch a cross-platform window with `MacDesktopApp.Create()` and `[STAThread]` (ready for JIT, Trimming, and `PublishAot=true`, with `F12` DevTools enabled):

```csharp
using System;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        MacDesktopApp.Create()
            .UseTitle("Hello MacUI.Sharp")
            .UseSize(960, 640)
            .UseHighDpi(true)
            .UseTextRendering(MacTextRenderingMode.Auto)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(MacLocalization.English)
            .UseDevTools(MacKey.F12)
            .UseContent(root =>
            {
                var darkSwitch = new MacSwitch(false, "Dark Mode");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

                var toastBtn = new MacPushButton("Show Toast", MacButtonVariant.Primary);
                toastBtn.Clicked += () => MacMessage.Success("Hello from MacUI.Sharp!");

                return new MacCard("Welcome to MacUI.Sharp", "V1.0-BETA")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                        .AddRange(darkSwitch, toastBtn)
                }.WithMargin(24f);
            })
            .Run();
    }
}
```

### Headless UI Testing (`MacUI.Sharp.Headless`)

With `MacUI.Sharp.Headless`, run deterministic UI interaction tests and offscreen Skia rendering API PNG snapshots in Windows / Linux CI without a display server or OS window:

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;

var nameInput = new MacTextField("Enter your name") { Name = "NameInput" };
var greeting = new MacLabel("Waiting...") { Name = "GreetingLabel" };
var submitBtn = new MacPushButton("Submit", MacButtonVariant.Primary) { Name = "SubmitBtn" };
submitBtn.Clicked += () => greeting.Text = $"Hello, {nameInput.Text}!";

var view = new MacStackPanel(MacOrientation.Vertical, 12f)
    .AddRange(nameInput, submitBtn, greeting);

using var session = MacTestSession.Create(view, width: 640f, height: 360f);

session
    .Click(session.FindByName<MacTextField>("NameInput")!)
    .TypeText("MacUI.Sharp")
    .Click(session.FindByName<MacPushButton>("SubmitBtn")!)
    .PumpUntilIdle();

byte[] png = session.RenderToPngBytes(); // Offscreen Skia rendering API PNG snapshot
```

### Links

- Documentation Wiki: <https://xiaobai-lethe.github.io/MacUI.Sharp/>
- Source, Interactive Demo & Reference App (`samples/MacNotes`): <https://github.com/xiaobai-Lethe/MacUI.Sharp>
- License: MIT
