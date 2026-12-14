# MacUI.Sharp

**简体中文** · **[English](#english)** · **[在线文档 / Wiki](https://xiaobai-lethe.github.io/MacUI.Sharp/)** · **[GitHub](https://github.com/xiaobai-Lethe/MacUI.Sharp)**

![MacUI.Sharp Preview](https://raw.githubusercontent.com/xiaobai-Lethe/MacUI.Sharp/main/docs/public/images/studio-overview-light.png)

---

## 简体中文

**MacUI.Sharp** 是一个面向 **Windows** 与 **Linux** 的 C# 仿 macOS 桌面 UI 框架，提供 **经典 Sequoia** 与 **macOS 26 液态玻璃（Liquid Glass）** 双视觉风格，直接支持 **`.NET Framework 4.8`** 及 **`.NET 8 / 9 / 10 / 11`**。

### 核心特性

- **双风格与光学液态玻璃**：支持经典 Sequoia 与液态玻璃风格、浅色 / 深色模式及 8 种强调色，提供可选 SkSL 光学折射边缘着色器，一行 `MacConfig.SetDarkMode(true)` 同步所有窗口。
- **125+ 开箱即用控件与 342 套内置矢量图标**：覆盖窗口、侧边栏、表单与 `MacForm` 校验、跨窗独立 OS 浮层弹窗、日期取色器、虚拟化大表格、图表、代码编辑器（支持编程连字）、多片段富文本 `MacRichTextBlock`、自定义矢量画布 `MacDrawingSurface`、属性面板与系统托盘，附带可检索的 `MacIconCatalog` 图标库。
- **国际化排版、富文本与高清文字**：内置 Windows Per-Monitor V2 高分屏、动态 DPI 缓存联动与真实显示器次像素排列检测，支持 Unicode 双向文本（BiDi）、原子化 ZWJ 彩色 Emoji、CJK 文字系统字体回退、自定义字体 `MacFontRegistry`、OpenType 特性及 GFM Markdown。
- **矢量图形、SVG、流式动图与多格式导出**：提供完整 `IMacVectorCanvas` 矢量渲染API 与进阶 SVG 支持，内置按字节预算管理的 LRU 图像缓存、EXIF 自动纠偏、降采样异步加载与 O(1) 流式 APNG / GIF 动图，支持导出 PNG / WebP / JPEG / 矢量 SVG / 多页矢量 PDF。
- **桌面原生集成与完整窗口能力**：内置 `MacDragDropManager`、`IRichClipboard`（图片 / HTML / 文件）、Win32 OLE 与 Linux Xdnd / Wayland 双向拖放、Windows 11 贴靠布局（Snap Layouts）与 Vista+ COM 现代文件对话框、Linux 原生 D-Bus SNI 系统托盘、无边框全屏/置顶/穿透等高级窗口能力及 `MacScreen` 多屏枚举；`.NET 8–11` 全面支持 NativeAOT / Trimming 与 SourceLink。
- **高性能跨平台渲染API与 GPU 自愈**：Windows 支持 `ANGLE (D3D11) → WGL → 软件渲染`，Linux 提供生产级原生 Wayland 协议栈（分数缩放 / 浮层 / 输入法 / 拖拽）与 X11（`EGL → GLX → 软件渲染`）及 XDG Portal，内置 GPU 设备丢失自愈与安全回退；Skia 渲染API 内置九宫格阴影、渐变着色器与 HarfBuzz 塑形 LRU 缓存、零分配超椭圆路径及大文档视口裁剪。
- **统一的快捷入口与 MVVM 绑定**：提供 `MacDesktopApp`、`MacApp`、`MacConfig`、`MacMessage`、`MacNotification`、`MacModal`、`MacDrawerHost`、`MacDispatcher`、`MacEventHub`、全控件 `ICommand` / `MacAsyncRelayCommand` 与 `MacBindingScope`。

### 安装 NuGet 包

**推荐一键安装**（自动包含核心框架、Skia 渲染API 以及 Windows / Linux 全部原生桌面后端）：

```bash
dotnet add package MacUI.Sharp.Desktop --version 0.7.0-rc.4
```

也可按需单独引用各模块包或安装官方项目模板：

| 包名 | 用途 | 安装命令 |
| :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | **一键桌面聚合包（推荐）**：包含 Core + Skia + Win32 + Linux | `dotnet add package MacUI.Sharp.Desktop --version 0.7.0-rc.4` |
| **`MacUI.Sharp`** | 核心框架、主题、布局、125+ 控件、342 矢量图标与统一封装 | `dotnet add package MacUI.Sharp --version 0.7.0-rc.4` |
| **`MacUI.Sharp.Skia`** | SkiaSharp 渲染API、GPU 自愈、矢量绘图、国际化排版、光学液态玻璃与多格式导出 | `dotnet add package MacUI.Sharp.Skia --version 0.7.0-rc.4` |
| **`MacUI.Sharp.Win32`** | Windows 原生窗口、Win11 贴靠布局、Vista+ COM 对话框、高分屏、OLE 拖拽、IME 与系统托盘 | `dotnet add package MacUI.Sharp.Win32 --version 0.7.0-rc.4` |
| **`MacUI.Sharp.Linux`** | Linux 生产级原生 Wayland / X11 窗口、XDG Portal、D-Bus SNI 托盘、Xdnd 与输入法 | `dotnet add package MacUI.Sharp.Linux --version 0.7.0-rc.4` |
| **`MacUI.Sharp.Templates`** | 官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`） | `dotnet new install MacUI.Sharp.Templates::0.7.0-rc.4` |

### 快速上手

安装 `MacUI.Sharp.Desktop` 后，使用 `MacDesktopApp.Create()` 与 `[STAThread]` 即可在 JIT、Trimming 与 `PublishAot=true` 下开箱运行跨平台桌面窗口：

```csharp
using System;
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
            .UseContent(root =>
            {
                var darkSwitch = new MacSwitch(false, "深色模式");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

                var toastBtn = new MacPushButton("弹出提示", MacButtonVariant.Primary);
                toastBtn.Clicked += () => MacMessage.Success("你好，MacUI.Sharp！");

                return new MacCard("欢迎使用 MacUI.Sharp", "V0.7-RC4")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                        .AddRange(darkSwitch, toastBtn)
                }.WithMargin(24f);
            })
            .Run();
    }
}
```

### 更多帮助

- 在线中文文档（Wiki）：<https://xiaobai-lethe.github.io/MacUI.Sharp/>
- 源码与双语交互示例：<https://github.com/xiaobai-Lethe/MacUI.Sharp>

---

## English

**MacUI.Sharp** is a cross-platform C# macOS-style desktop UI framework for **Windows** and **Linux**, featuring both **Classic Sequoia** and **macOS 26 Liquid Glass** styles with first-class support for **`.NET Framework 4.8`** and **`.NET 8 / 9 / 10 / 11`**.

### Highlights

- **Dual Visual Styles & Optical Liquid Glass**: Switch live between Classic Sequoia and macOS 26 Liquid Glass, Light / Dark mode, and 8 Apple accent colors across every window via `MacConfig`, with an optional SkSL optical refraction rim shader.
- **125+ Controls & 342 Built-In Vector Icons**: Covers desktop layouts, `MacForm` validation, cross-window OS popups (`IOsPopupWindow`), virtualized data grids, charts, code editor with ligatures, multi-span `MacRichTextBlock`, custom `MacDrawingSurface`, property grid, system tray, and the searchable `MacIconCatalog`.
- **International Typography, Rich Text & Crisp HiDPI**: Windows Per-Monitor V2 DPI scaling, dynamic DPI cache invalidation, real display subpixel geometry detection, Unicode BiDi (UAX #9), atomic ZWJ Emoji, script-aware CJK fallback, custom fonts (`MacFontRegistry`), OpenType features, and GFM Markdown.
- **Vector Graphics, SVG, Streaming Media & Export**: Full `IMacVectorCanvas` vector rendering API, upgraded SVG support, byte-budget LRU image caching, EXIF auto-orientation, async downsampled loading, O(1) streaming APNG / GIF animations, and PNG / WebP / JPEG / vector SVG / multi-page PDF export.
- **Native Desktop Integration & Full Window Control**: In-app `MacDragDropManager`, `IRichClipboard` (images, HTML, files), Win32 OLE & Linux Xdnd/Wayland drag-and-drop, Windows 11 Snap Layouts & modern Vista+ COM file dialogs, native Linux D-Bus StatusNotifierItem (SNI) tray, borderless fullscreen/topmost/click-through (`IAdvancedWindowCapability`), and `MacScreen` multi-monitor support — with `.NET 8–11` NativeAOT, Trimming, and SourceLink.
- **Self-Healing Cross-Platform Rendering API**: Automatic GPU device-lost recovery and safe GPU-to-CPU fallback (`ANGLE D3D11 → WGL → Software` on Windows; production native Wayland stack with fractional scaling/popups/IME/DnD & X11 `EGL → GLX → Software` plus XDG Portal on Linux), backed by 9-slice shadow caching, gradient shader & HarfBuzz LRU pools, zero-allocation squircles, and large-document viewport culling.
- **Fluent Facades & MVVM Binding**: Build apps quickly with `MacDesktopApp`, `MacApp`, `MacConfig`, `MacMessage`, `MacNotification`, `MacModal`, `MacDrawerHost`, `MacDispatcher`, `MacEventHub`, `ICommand` / `MacAsyncRelayCommand`, and `MacBindingScope`.

### Packages

**Recommended single-package install** (bundles Core, Skia Rendering API, and both Windows & Linux desktop backends):

```bash
dotnet add package MacUI.Sharp.Desktop --version 0.7.0-rc.4
```

Or install individual modular packages and the official `dotnet new` templates:

| Package | Description | Install |
| :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | **Single-install desktop bundle (Recommended)**: Core + Skia + Win32 + Linux | `dotnet add package MacUI.Sharp.Desktop --version 0.7.0-rc.4` |
| **`MacUI.Sharp`** | Core framework, themes, layouts, 125+ controls, 342 vector icons & facades | `dotnet add package MacUI.Sharp --version 0.7.0-rc.4` |
| **`MacUI.Sharp.Skia`** | SkiaSharp rendering API, self-healing GPU, vector drawing, BiDi/HarfBuzz typography, optical Liquid Glass & SVG/PDF export | `dotnet add package MacUI.Sharp.Skia --version 0.7.0-rc.4` |
| **`MacUI.Sharp.Win32`** | Native Windows (Win32) windowing, Win11 Snap Layouts, Vista+ COM dialogs, HiDPI, OLE drag-drop, IME & tray | `dotnet add package MacUI.Sharp.Win32 --version 0.7.0-rc.4` |
| **`MacUI.Sharp.Linux`** | Production native Linux Wayland & X11 windowing, XDG Portal, D-Bus SNI tray, Xdnd & IME | `dotnet add package MacUI.Sharp.Linux --version 0.7.0-rc.4` |
| **`MacUI.Sharp.Templates`** | Official `dotnet new` project templates (`macui-app` / `macui-mvvm`) | `dotnet new install MacUI.Sharp.Templates::0.7.0-rc.4` |

### Quick Start

After installing `MacUI.Sharp.Desktop`, launch a cross-platform desktop window with `MacDesktopApp.Create()` and `[STAThread]` (ready out of the box for JIT, Trimming, and `PublishAot=true`):

```csharp
using System;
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
            .UseContent(root =>
            {
                var darkSwitch = new MacSwitch(false, "Dark Mode");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

                var toastBtn = new MacPushButton("Show Toast", MacButtonVariant.Primary);
                toastBtn.Clicked += () => MacMessage.Success("Hello from MacUI.Sharp!");

                return new MacCard("Welcome to MacUI.Sharp", "V0.7-RC4")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                        .AddRange(darkSwitch, toastBtn)
                }.WithMargin(24f);
            })
            .Run();
    }
}
```

### Links

- Documentation Wiki: <https://xiaobai-lethe.github.io/MacUI.Sharp/>
- Source & Interactive Demo: <https://github.com/xiaobai-Lethe/MacUI.Sharp>
- License: MIT
