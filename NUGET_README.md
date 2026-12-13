# MacUI.Sharp

**简体中文** · **[English](#english)** · **[在线文档 / Wiki](https://xiaobai-lethe.github.io/MacUI.Sharp/)** · **[GitHub](https://github.com/xiaobai-Lethe/MacUI.Sharp)**

![MacUI.Sharp Preview](https://raw.githubusercontent.com/xiaobai-Lethe/MacUI.Sharp/main/docs/public/images/studio-overview-light.png)

---

## 简体中文

**MacUI.Sharp** 是一个面向 **Windows** 与 **Linux** 的 C# 仿 macOS 桌面 UI 框架，提供 **经典 Sequoia** 与 **macOS 26 液态玻璃（Liquid Glass）** 双视觉风格，直接支持 **`.NET Framework 4.8`** 及 **`.NET 8 / 9 / 10 / 11`**。

### 核心特性

- **双风格与实时切换**：支持经典 Sequoia 与液态玻璃风格、浅色 / 深色模式及 8 种强调色，一行 `MacConfig.SetDarkMode(true)` 同步所有窗口。
- **125 个开箱即用的控件**：覆盖窗口、侧边栏、双向滚动、按钮、表单、菜单、浮层、日期取色器、十万行虚拟化表格、图表、代码编辑器、属性面板与系统托盘。
- **高分屏与清晰文字（HiDPI + ClearType）**：内置 Windows Per-Monitor V2 高分屏适配、ClearType 亚像素与物理像素对齐渲染，支持在运行时切换文字清晰度模式。
- **统一的快捷入口**：提供 `MacApp`、`MacConfig`、`MacMessage`、`MacNotification`、`MacModal`、`MacDrawerHost`、`MacDispatcher` 与 `MacEventHub`，几行代码即可搭建完整桌面应用。
- **稳定的跨平台渲染**：Windows 支持 `ANGLE (D3D11) → WGL → 软件渲染` 自动回退，Linux 支持 `EGL → GLX → 软件渲染` 自动回退，并内置异常显卡黑名单。
- **内置中英文多语言与中文输入法**：支持运行时无刷新切换简体中文 / English，Windows 接入 `Imm32`、Linux 接入 `XIM`。
- **实验性神奇最小化动画（Genie Effect）**：可选开启仿 macOS 的窗口最小化 / 还原曲面动画。

### 安装 NuGet 包

| 包名 | 用途 | 安装命令 |
| :--- | :--- | :--- |
| **`MacUI.Sharp`** | 核心框架、主题、布局、125 个控件与统一封装 | `dotnet add package MacUI.Sharp --prerelease` |
| **`MacUI.Sharp.Skia`** | SkiaSharp 渲染后端、超椭圆圆角与毛玻璃效果 | `dotnet add package MacUI.Sharp.Skia --prerelease` |
| **`MacUI.Sharp.Win32`** | Windows 原生窗口、高分屏、IME 与系统托盘 | `dotnet add package MacUI.Sharp.Win32 --prerelease` |
| **`MacUI.Sharp.Linux`** | Linux X11 / Wayland 原生窗口、DPI 缩放、XIM 与系统托盘 | `dotnet add package MacUI.Sharp.Linux --prerelease` |
| **`MacUI.Sharp.Templates`** | 官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`） | `dotnet new install MacUI.Sharp.Templates::0.2.0-rc.4` |

### 快速上手

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

MacApp.Create()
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

        return new MacCard("欢迎使用 MacUI.Sharp", "V0.2-RC4")
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(darkSwitch, toastBtn)
        }.WithMargin(24f);
    })
    .Run();
```

### 更多帮助

- 在线中文文档（Wiki）：<https://xiaobai-lethe.github.io/MacUI.Sharp/>
- 源码与 14 页双语示例：<https://github.com/xiaobai-Lethe/MacUI.Sharp>

---

## English

**MacUI.Sharp** is a cross-platform C# macOS-style desktop UI framework for **Windows** and **Linux**, featuring both **Classic Sequoia** and **macOS 26 Liquid Glass** styles with first-class support for **`.NET Framework 4.8`** and **`.NET 8 / 9 / 10 / 11`**.

### Highlights

- **Dual Visual Styles**: Switch seamlessly at runtime between Classic Sequoia and Liquid Glass, Light / Dark mode, and 8 Apple accent colors across every open window via `MacConfig`.
- **125 Ready-to-Use Controls**: Includes custom window chrome, sidebars, bidirectional scroll viewers, buttons, forms, menus, overlays, date/time/color pickers, 100k-row virtualized data grids, charts, code editor, property grid, and native system tray icons.
- **Crisp HiDPI & ClearType Text**: Built-in Windows Per-Monitor V2 DPI awareness, ClearType subpixel hinting, and physical-pixel baseline snapping (`MacTextRenderingMode`).
- **Fluent App & Utility Facades**: Launch apps and trigger UI feedback in one line with `MacApp`, `MacConfig`, `MacMessage`, `MacNotification`, `MacModal`, `MacDrawerHost`, `MacDispatcher`, and `MacEventHub`.
- **Resilient Rendering API**: Automatic GPU-to-CPU fallback (`ANGLE D3D11 → WGL → Software` on Windows; `EGL → GLX → Software` on Linux) with built-in problematic GPU driver blacklisting.
- **Built-In Localization & Native IME**: Live Simplified Chinese / English switching (`MacLocalization`) plus Win32 `Imm32` and Linux `XIM` IME support.
- **Experimental macOS Genie Effect**: Optional curved Genie and Scale window minimize/restore animations.

### Packages

| Package | Description | Install |
| :--- | :--- | :--- |
| **`MacUI.Sharp`** | Core framework, themes, layouts, 125 controls, and unified facades | `dotnet add package MacUI.Sharp --prerelease` |
| **`MacUI.Sharp.Skia`** | SkiaSharp rendering backend, Apple Squircles, and Liquid Glass blur | `dotnet add package MacUI.Sharp.Skia --prerelease` |
| **`MacUI.Sharp.Win32`** | Native Windows (Win32) windowing, Per-Monitor V2 HiDPI, IME & tray | `dotnet add package MacUI.Sharp.Win32 --prerelease` |
| **`MacUI.Sharp.Linux`** | Native Linux (X11 / Wayland) windowing, DPI scaling, XIM & tray | `dotnet add package MacUI.Sharp.Linux --prerelease` |
| **`MacUI.Sharp.Templates`** | Official `dotnet new` project templates (`macui-app` / `macui-mvvm`) | `dotnet new install MacUI.Sharp.Templates::0.2.0-rc.4` |

### Quick Start

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

MacApp.Create()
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

        return new MacCard("Welcome to MacUI.Sharp", "V0.2-RC4")
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(darkSwitch, toastBtn)
        }.WithMargin(24f);
    })
    .Run();
```

### Links

- Documentation Wiki: <https://xiaobai-lethe.github.io/MacUI.Sharp/>
- Source & Interactive Demo: <https://github.com/xiaobai-Lethe/MacUI.Sharp>
- License: MIT
