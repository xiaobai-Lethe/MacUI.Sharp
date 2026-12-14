# MacUI.Sharp

**简体中文** · **[English](#english)** · **[在线文档 / Wiki](https://xiaobai-lethe.github.io/MacUI.Sharp/)** · **[GitHub](https://github.com/xiaobai-Lethe/MacUI.Sharp)**

![MacUI.Sharp Preview](https://raw.githubusercontent.com/xiaobai-Lethe/MacUI.Sharp/main/docs/public/images/studio-overview-light.png)

---

## 简体中文

**MacUI.Sharp** 是一个面向 **Windows** 与 **Linux** 的 C# 仿 macOS 桌面 UI 框架，提供 **经典 Sequoia** 与 **macOS 26 液态玻璃（Liquid Glass）** 双视觉风格，直接支持 **`.NET Framework 4.8`** 及 **`.NET 8 / 9 / 10 / 11`**。

### 核心特性

- **双风格与实时切换**：支持经典 Sequoia 与液态玻璃风格、浅色 / 深色模式及 8 种强调色，一行 `MacConfig.SetDarkMode(true)` 同步所有窗口。
- **125 个开箱即用控件 + 342 个内置苹果风格矢量图标**：覆盖窗口、侧边栏、双向滚动、按钮、表单与 `MacForm` 校验、菜单、跨窗独立 OS 浮层弹窗、日期取色器、十万行虚拟化表格、图表、代码编辑器、属性面板与系统托盘，附带可检索的 `MacIconGlyph` / `MacIconCatalog` 图标库。
- **应用内拖拽、富格式剪贴板与 OS 双向拖放**：内置 `MacDragDropManager`、`IRichClipboard`（图片 / HTML / 文件），支持 Win32 OLE 与 Linux Xdnd 双向拖拽。
- **完整桌面窗口与多屏能力**：支持无边框真全屏、置顶、透明度、点击穿透、尺寸约束（`IAdvancedWindowCapability`）与 `MacScreen` 多显示器枚举；`.NET 8–11` 全面支持 NativeAOT / Trimming 与 SourceLink。
- **高分屏与清晰文字（HiDPI + ClearType）**：内置 Windows Per-Monitor V2 高分屏适配、HarfBuzz 复杂文字排版、ClearType 亚像素与物理像素对齐渲染。
- **稳定的跨平台渲染API**：Windows 支持 `ANGLE (D3D11) → WGL → 软件渲染` 自动回退，Linux 支持真实原生 Wayland（`xdg_toplevel` / `wl_egl_window` / `wl_shm`）与 X11（`EGL → GLX → 软件渲染`），并接入 XDG Desktop Portal 原生文件框与系统托盘。
- **统一的快捷入口与 MVVM 绑定**：提供 `MacDesktopApp`、`MacApp`、`MacConfig`、`MacMessage`、`MacNotification`、`MacModal`、`MacDrawerHost`、`MacDispatcher`、`MacEventHub`、全控件 `ICommand` / `MacAsyncRelayCommand` 与 `MacBindingScope`。

### 安装 NuGet 包

**推荐一键安装**（自动包含核心框架、Skia 渲染API 以及 Windows / Linux 全部原生桌面后端）：

```bash
dotnet add package MacUI.Sharp.Desktop --version 0.5.0-rc.4
```

也可按需单独引用各模块包或安装官方项目模板：

| 包名 | 用途 | 安装命令 |
| :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | **一键桌面聚合包（推荐）**：包含 Core + Skia + Win32 + Linux | `dotnet add package MacUI.Sharp.Desktop --version 0.5.0-rc.4` |
| **`MacUI.Sharp`** | 核心框架、主题、布局、125 控件、342 矢量图标与统一封装 | `dotnet add package MacUI.Sharp --version 0.5.0-rc.4` |
| **`MacUI.Sharp.Skia`** | SkiaSharp 渲染API、超椭圆圆角、HarfBuzz 与毛玻璃效果 | `dotnet add package MacUI.Sharp.Skia --version 0.5.0-rc.4` |
| **`MacUI.Sharp.Win32`** | Windows 原生窗口、高分屏、OLE 拖拽、IME 与系统托盘 | `dotnet add package MacUI.Sharp.Win32 --version 0.5.0-rc.4` |
| **`MacUI.Sharp.Linux`** | Linux X11 / 原生 Wayland 窗口、XDG Portal、Xdnd、XIM 与托盘 | `dotnet add package MacUI.Sharp.Linux --version 0.5.0-rc.4` |
| **`MacUI.Sharp.Templates`** | 官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`） | `dotnet new install MacUI.Sharp.Templates::0.5.0-rc.4` |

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

                return new MacCard("欢迎使用 MacUI.Sharp", "V0.5-RC4")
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
- 源码与 14 页双语示例：<https://github.com/xiaobai-Lethe/MacUI.Sharp>

---

## English

**MacUI.Sharp** is a cross-platform C# macOS-style desktop UI framework for **Windows** and **Linux**, featuring both **Classic Sequoia** and **macOS 26 Liquid Glass** styles with first-class support for **`.NET Framework 4.8`** and **`.NET 8 / 9 / 10 / 11`**.

### Highlights

- **Dual Visual Styles**: Switch seamlessly at runtime between Classic Sequoia and Liquid Glass, Light / Dark mode, and 8 Apple accent colors across every open window via `MacConfig`.
- **125 Controls + 342 Built-In Apple-Style Vector Icons**: Full suite of desktop controls, `MacForm` / `INotifyDataErrorInfo` validation, cross-window OS top-level popups (`IOsPopupWindow`), plus a searchable 342-icon `MacIconGlyph` / `MacIconCatalog` library.
- **Drag & Drop + Rich Clipboard**: Unified in-app `MacDragDropManager`, `IRichClipboard` (images, HTML, files), and bidirectional OS drag-and-drop (AOT-friendly Win32 OLE & live Linux Xdnd).
- **Advanced Window & Multi-Screen Controls**: True borderless fullscreen, topmost, opacity, click-through, min/max bounds (`IAdvancedWindowCapability`), `MacScreen` multi-monitor enumeration, plus `.NET 8–11` NativeAOT / Trimming & SourceLink readiness.
- **Crisp HiDPI, HarfBuzz & ClearType Text**: Built-in Windows Per-Monitor V2 DPI awareness, HarfBuzz complex shaping, ClearType subpixel hinting, and physical-pixel baseline snapping (`MacTextRenderingMode`).
- **Resilient Cross-Platform Rendering API**: Automatic GPU-to-CPU fallback (`ANGLE D3D11 → WGL → Software` on Windows; real interactive native Wayland & X11 `EGL → GLX → Software` on Linux) with XDG Desktop Portal file dialogs and native tray icons.
- **Fluent Facades & MVVM Binding**: Build apps rapidly with `MacDesktopApp`, `MacApp`, `MacConfig`, `MacMessage`, `MacNotification`, `MacModal`, `MacDrawerHost`, `MacDispatcher`, `MacEventHub`, `ICommand` / `MacAsyncRelayCommand`, and `MacBindingScope`.

### Packages

**Recommended single-package install** (bundles Core, Skia Rendering API, and both Windows & Linux desktop backends):

```bash
dotnet add package MacUI.Sharp.Desktop --version 0.5.0-rc.4
```

Or install individual modular packages and the official `dotnet new` templates:

| Package | Description | Install |
| :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | **Single-install desktop bundle (Recommended)**: Core + Skia + Win32 + Linux | `dotnet add package MacUI.Sharp.Desktop --version 0.5.0-rc.4` |
| **`MacUI.Sharp`** | Core framework, themes, layouts, 125 controls, 342 vector icons & facades | `dotnet add package MacUI.Sharp --version 0.5.0-rc.4` |
| **`MacUI.Sharp.Skia`** | SkiaSharp rendering API, Apple Squircles, HarfBuzz & Liquid Glass blur | `dotnet add package MacUI.Sharp.Skia --version 0.5.0-rc.4` |
| **`MacUI.Sharp.Win32`** | Native Windows (Win32) windowing, HiDPI, OLE drag-drop, IME & tray | `dotnet add package MacUI.Sharp.Win32 --version 0.5.0-rc.4` |
| **`MacUI.Sharp.Linux`** | Native Linux (X11 / Wayland) windowing, XDG Portal, Xdnd, XIM & tray | `dotnet add package MacUI.Sharp.Linux --version 0.5.0-rc.4` |
| **`MacUI.Sharp.Templates`** | Official `dotnet new` project templates (`macui-app` / `macui-mvvm`) | `dotnet new install MacUI.Sharp.Templates::0.5.0-rc.4` |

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

                return new MacCard("Welcome to MacUI.Sharp", "V0.5-RC4")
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
