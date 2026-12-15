# 快速上手指南 (Getting Started)

本指南介绍如何在 **Windows（Win32）** 与 **Linux（X11 / 原生 Wayland）** 上快速安装并使用 **MacUI.Sharp（V1.0-BETA）**，跑起你的第一个仿 macOS 桌面应用。整个接入过程不再需要手动拼装 4 个模块包或编写冗长的平台宿主代码，一条命令加几十行 C# 即可开始开发。

---

## 1. 一分钟快速开始：单包安装 + `MacDesktopApp.Create()`

### 1.1 创建项目并安装一键聚合包

新建一个控制台或桌面项目，安装 **`MacUI.Sharp.Desktop`**（版本 **`1.0.0-beta.1`**）。它已经把核心框架、SkiaSharp 渲染API 以及 Windows（Win32）和 Linux（X11 / 原生 Wayland）桌面后端全部打包在一起：

```bash
dotnet new console -n MyMacApp
cd MyMacApp
dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1
```

在 `.csproj` 中按需补充几项常用配置（Windows 下推荐 `WinExe` 隐藏控制台黑框；同时兼容 `.NET Framework 4.8` 时请显式加上 `<Prefer32Bit>false</Prefer32Bit>` 避免 32/64 位原生库错配）：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <!-- 可按需填写单个或多个目标框架：net48;net8.0;net9.0;net10.0;net11.0 -->
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <Prefer32Bit>false</Prefer32Bit>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="MacUI.Sharp.Desktop" Version="1.0.0-beta.1" />
  </ItemGroup>

  <!-- 仅在目标包含 net48 时需要：无需本机安装 .NET 4.8 Developer Pack，Windows 与 Linux 均可编译 -->
  <ItemGroup Condition="'$(TargetFramework)' == 'net48'">
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net48" Version="1.0.3" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

### 1.2 编写 `Program.cs`

将下面的代码复制到 `Program.cs`。通过 **`MacDesktopApp.Create()`** 启动应用，框架会自动完成当前操作系统的平台注册，无需手写 `if (IsWindows)` 判断，也没有运行时反射，在 `.NET Framework 4.8` 与 `.NET 8–11`（含 NativeAOT / 代码裁剪）下都能直接运行；同时可直接链式启用内置 `F12` 开发者工具、窗口最大尺寸上限、Windows 11 贴靠布局命中测试、Liquid Glass 光学边缘折射以及 Linux 原生 Wayland 选项：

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

namespace MyMacApp;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        bool preferWayland = Array.Exists(
            args,
            arg => string.Equals(arg, "--wayland", StringComparison.OrdinalIgnoreCase));

        MacDesktopApp.Create()
            .UseDevTools(MacKey.F12)
            .UseTitle("MyMacApp", "MacUI.Sharp V1.0-BETA")
            .UseSize(980, 640, minWidth: 680, minHeight: 440)
            .WithMaxWindowSize(1600, 1000)
            .WithSnapLayoutHitTest(true)
            .UseHighDpi(true)
            .UseTextRendering(MacTextRenderingMode.Auto)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .WithLiquidGlassRefraction(true, 0.35f)
            .UseLanguage(MacLocalization.ChineseSimplified)
            .PreferWayland(preferWayland)
            .UseSidebar(_ =>
            {
                var sidebar = new MacSidebar()
                    .AddItem(new MacSidebarItem("home", "概览", MacIconGlyph.Overview, Section: "工作区"))
                    .AddItem(new MacSidebarItem("style", "外观与材质", MacIconGlyph.Palette, Badge: "V1.0-BETA", Section: "工作区"))
                    .AddItem(new MacSidebarItem("settings", "偏好设置", MacIconGlyph.Settings, Section: "系统"));
                sidebar.SelectedId = "home";
                return sidebar;
            })
            .UseContent(root =>
            {
                var greeting = new MacLabel("你好，MacUI.Sharp！", MacTypographyRole.LargeTitle);
                var backendInfo = new MacLabel(
                    $"当前渲染API：{root.ActiveBackendLabel} · 按 F12 打开开发者工具",
                    MacTypographyRole.Callout)
                {
                    IsSecondary = true
                };

                int count = 0;
                var countLabel = new MacLabel("点击计数：0", MacTypographyRole.Body);

                var actionBtn = new MacPushButton("点击 +1", MacButtonVariant.Primary)
                {
                    Icon = MacIconGlyph.Sparkles
                };
                actionBtn.Clicked += () =>
                {
                    count++;
                    countLabel.Text = $"点击计数：{count}";
                    MacMessage.Success($"已点击 {count} 次");
                };

                var darkSwitch = new MacSwitch(false, "深色模式");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

                var glassSwitch = new MacSwitch(true, "液态玻璃（Liquid Glass）");
                glassSwitch.Toggled += isGlass =>
                    MacConfig.SetVisualStyle(isGlass ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);

                var card = new MacCard("快速交互演示", "切换主题外观或点击按钮体验即时响应")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 14f)
                        .AddRange(
                            countLabel,
                            new MacStackPanel(MacOrientation.Horizontal, 14f)
                            {
                                VerticalChildAlignment = MacVerticalAlignment.Center
                            }.AddRange(actionBtn, darkSwitch, glassSwitch))
                };

                return new MacScrollViewer
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 16f)
                        .AddRange(greeting, backendInfo, card)
                        .WithPadding(24f)
                };
            })
            .Run();
    }
}
```

无需任何额外平台样板代码，同一份代码即可直接在 Windows 与 Linux（X11 或原生 Wayland）上启动：

```bash
# Windows（Win32）或 Linux X11 直接运行
dotnet run

# Linux Wayland 桌面会话下启用原生 Wayland 后端运行（不支持时自动回退 X11）
dotnet run -- --wayland
```

启动后即可看到带侧边栏、自定义标题栏和实时液态玻璃切换的原生窗口，随时按 **`F12`** 即可呼出零反射内置开发者工具检查视觉树、布局边界与脏矩形热力图。

> **为什么建议保留 `[STAThread]`？**
> Windows 下的原生文件/目录对话框（COM `IFileOpenDialog`）、剪贴板以及 OLE 双向文件拖放都依赖 STA 线程模型；在 `Main` 上标注 `[STAThread]` 在 Linux 上会被安全忽略，写一份代码即可兼顾双平台。

> **按需分包引用（可选）**
> 如果你的项目只面向单一操作系统或编写无头 CI 自动化测试，也可以不装聚合包，改为按需安装 `MacUI.Sharp` + `MacUI.Sharp.Skia` + `MacUI.Sharp.Win32`（调用 `MacApp.Create().UseWin32()`）、`MacUI.Sharp.Linux`（调用 `MacApp.Create().UseLinux()`）或 `MacUI.Sharp.Headless`，版本号同样为 `1.0.0-beta.1`。

---

## 2. 使用官方 `dotnet new` 项目模板

如果你打算从零新建一个完整应用，直接安装官方模板包 **`MacUI.Sharp.Templates`** 是更省心的做法。生成的项目会自动带好 Windows Per-Monitor V2 高分屏清单（`app.manifest`）、`.NET Framework 4.8` 配置文件（`App.config`）以及 `MacUI.Sharp.Desktop` 引用：

```bash
# 1. 安装官方模板包
dotnet new install MacUI.Sharp.Templates::1.0.0-beta.1

# 2. 创建标准桌面应用（默认 net10.0、简体中文）
dotnet new macui-app -n MyMacApp

# 3. 创建带 MVVM 与多窗口管理的桌面应用
dotnet new macui-mvvm -n MyStudioApp

# 4. 创建时直接启用 NativeAOT 配置，或指定目标框架与初始语言
dotnet new macui-app -n MyFastApp --aot
dotnet new macui-mvvm -n MyLegacyApp -f net48 --lang zh-CN

# 5. 进入目录运行
cd MyMacApp
dotnet run
```

| 模板短名称 | 适用场景 | 常用参数 |
| :--- | :--- | :--- |
| **`macui-app`** | 标准桌面应用起步（侧边栏导航、主题切换、轻提示与通知） | `-f`：`net48` / `net8.0` / `net9.0` / `net10.0` / `net11.0`<br>`--lang`：`zh-CN` / `en-US`<br>`--aot`：启用 NativeAOT 发布配置（`.NET 8–11`） |
| **`macui-mvvm`** | MVVM 多窗口工作台（`MacBindableObject`、命令绑定、原生文件框与多窗口管理） | 同上 |

需要卸载模板包时执行 `dotnet new uninstall MacUI.Sharp.Templates` 即可。

---

## 3. 支持平台与目标框架一览

MacUI.Sharp 专注服务 **Windows** 与 **Linux** 桌面场景，同时兼顾存量 `.NET Framework 4.8` 项目和现代 `.NET 8–11`：

| 目标框架 | Windows（Win32） | Linux（X11 + 原生 Wayland） | NativeAOT / 代码裁剪 |
| :--- | :---: | :---: | :---: |
| **`.NET Framework 4.8`**（`net48`） | 支持编译与运行 | 仅编译（通过引用程序集） | 不适用（标准 JIT） |
| **`.NET 8`**（`net8.0`，LTS） | 支持编译与运行 | 支持编译与运行 | 支持 |
| **`.NET 9`**（`net9.0`） | 支持编译与运行 | 支持编译与运行 | 支持 |
| **`.NET 10`**（`net10.0`，LTS） | 支持编译与运行 | 支持编译与运行 | 支持 |
| **`.NET 11`**（`net11.0`） | 支持编译与运行 | 支持编译与运行 | 支持 |

### 运行环境要求

- **Windows 10 / 11（Win32）**：开发期安装 .NET 8–11 SDK 即可（构建 `net48` 会自动拉取引用程序集）；运行 `net48` 程序依赖系统自带的 .NET Framework 4.8 运行时。
- **Linux（Ubuntu / Debian / Fedora / Arch 等）**：安装 .NET 8–11 SDK；桌面运行需系统具备 `libx11-6`（X11）或 `libwayland-client0`（原生 Wayland）、`libfontconfig1`、`libfreetype6`、`libegl1` / `libgl1` 以及常用中文字体包（具体发行版安装命令见[常见问题与排错手册](../help/faq-and-troubleshooting.md)）。

---

## 4. NativeAOT 与代码裁剪（Trimming）快速指南

在 **`.NET 8 / 9 / 10 / 11`** 上，MacUI.Sharp 全部核心库与平台包都已声明 `IsTrimmable=true` 与 `IsAotCompatible=true`，可以直接编译为无运行时依赖的本机单文件可执行程序。

### 4.1 `.csproj` 配置

在项目文件中打开 `<PublishAot>true</PublishAot>`（若只需裁剪自包含发布而不编译本机 AOT，可改为 `<PublishTrimmed>true</PublishTrimmed>`）：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <PublishAot>true</PublishAot>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="MacUI.Sharp.Desktop" Version="1.0.0-beta.1" />
  </ItemGroup>
</Project>
```

### 4.2 使用零反射引导入口

只要你的入口写成 **`MacDesktopApp.Create()`**，或在现有 `MacApp.Create()` 链式调用中显式接上 **`.UseDesktopPlatform()`**：

```csharp
// 写法一（推荐）
MacDesktopApp.Create()
    .UseTitle("NativeAOT App")
    .UseContent(_ => new MacLabel("Hello NativeAOT!"))
    .Run();

// 写法二（在已有 MacApp.Create() 链上显式绑定）
MacApp.Create()
    .UseDesktopPlatform()
    .UseTitle("NativeAOT App")
    .UseContent(_ => new MacLabel("Hello NativeAOT!"))
    .Run();
```

`UseDesktopPlatform()` 在 `.NET 8+` 上直接基于 `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()` 做编译期可折叠判断，不依赖任何反射扫描。发布 Windows 二进制时，ILLink / NativeAOT 会自动把 Linux 后端代码整块裁掉；发布 Linux 二进制时则会把 Win32 后端代码整块裁掉。

### 4.3 发布命令

```bash
# Windows x64 原生 AOT 发布（需在 Windows 环境中安装 C++ Desktop 开发工具）
dotnet publish -c Release -r win-x64

# Linux x64 原生 AOT 发布（需在 Linux 环境中安装 clang / zlib1g-dev）
dotnet publish -c Release -r linux-x64
```

> 提示：使用 `dotnet new macui-app -n MyApp --aot` 可以直接生成已经配好 NativeAOT 选项的项目模板。

---

## 5. 常用启动配置与渲染API 策略

`MacAppBuilder` 把绝大多数窗口、外观和渲染API 设置都收敛成了直观的链式方法：

| 链式配置方法 | 说明 |
| :--- | :--- |
| `UseDevTools(MacKey.F12, configure?)` | 挂载零反射内置开发者工具（`MacDevToolsOverlay`），运行期按 `F12` 即可查看视觉树、属性、事件、无障碍树与脏矩形热力图 |
| `UseTitle(title, subtitle?)` / `UseSize(w, h, minW?, minH?)` | 设置窗口标题、副标题、初始逻辑尺寸及最小缩放尺寸（DIP） |
| `WithMaxWindowSize(maxW, maxH)` | 设置窗口最大逻辑尺寸上限（DIP，`0` 表示不限制），跨平台映射至 Win32 `WM_GETMINMAXINFO`、Linux X11 `PMaxSize` 与 Wayland `xdg_toplevel` 约束 |
| `WithSnapLayoutHitTest(bool)` | 控制 Windows 11 贴靠布局（Snap Layouts）命中测试（默认开启），悬停绿色最大化交通灯按钮即可原生弹出贴靠布局菜单；Linux 下自动无感忽略 |
| `UseBorderlessChrome(bool)` / `UseResizable(bool)` | 控制无边框自绘标题栏（默认开启）与边缘缩放 |
| `UseTheme(mode, style, accent)` / `FollowSystemTheme(bool)` | 设置初始明暗模式、Classic / Liquid Glass 风格、强调色，或开启跟随系统外观 |
| `WithLiquidGlassRefraction(bool, float?)` | 开关并调节 Liquid Glass SkSL 光学边缘折射高光与强度（`[0..1]`，默认开启、`0.35f`）；在 `PowerSaver` 模式或无 SkSL 环境下自动安全降级 |
| `UseBackdrop(MacWindowBackdropType)` / `UseIcon(MacImageSource)` | 设置 Windows 11 Mica / Acrylic / Tabbed 或 Linux 模糊背景，以及任务栏窗口图标 |
| `UseHighDpi(bool)` / `UseTextRendering(MacTextRenderingMode)` | 控制每显示器高分屏缩放（默认开启）与 ClearType / 灰度清晰文字模式 |
| `UsePerformanceMode(MacPerformanceMode)` | 切换 `HighQuality`（极致画质）、`Balanced`（默认均衡）或 `PowerSaver`（省电） |
| `UseFrameRateMode(...)` / `UseTargetFps(int)` / `UseUnlimitedFrameRate(bool)` | 设定动画帧率策略（自动 VSync、固定上限或无上限解锁）；界面静止时始终按需休眠（0 FPS） |
| `UseRenderOnDemand(bool)` | 默认开启按需渲染，界面无变化和动画时事件循环进入内核等待，保持极低 CPU 占用 |
| `UseMinimizeEffect(...)` / `UseMaximizeEffect(...)` | 开启实验性 `Genie` 神奇效果或 `Scale` 缩放过渡动画 |
| `PreferWayland(bool)` | 在 Linux Wayland 会话下优先启用生产级原生 Wayland 后端（含合成器帧同步、分数倍缩放、OS 浮层与输入法）；处于 X11 会话或缺少运行时库时无感回退至 X11 |
| `UseSoftwareRenderer(bool)` | 强制使用 CPU 软件渲染API，便于在远程桌面、老旧显卡或虚拟机中快速排查 |
| `OnClosing(...)` / `UseHotkey(...)` / `ConfigureWindow(...)` | 拦截关闭确认、注册窗口快捷键，或在进入事件循环前访问底层 `IPlatformWindow` |

### 自动渲染API 探测、自愈与降级

不需要手工配置显卡后端，框架会按当前操作系统自动探测最优硬件渲染API，并在发生 GPU 设备重置或遇到虚拟机/问题驱动（如 `llvmpipe`、`SVGA3D`、`softpipe`、`Microsoft Basic Render Driver`）时自动完成上下文自愈或安全降级，保证窗口稳定打开：

- **Windows（Win32）**：`ANGLE (Direct3D 11)` → `WGL (OpenGL)` → `CPU 软件渲染API`（开启 Vulkan 探测时会在降级前尝试 `Vulkan`），并支持 ANGLE `EGL_CONTEXT_LOST` / WGL 重置自愈与软件 DIB 自动回退。
- **Linux（X11 / 原生 Wayland）**：默认走 X11 路径（现代 `EGL` → `GLX` → `CPU 软件渲染API`，带图形上下文丢失自愈恢复）；开启 `PreferWayland(true)`（或传递 `--wayland`）且运行在 Wayland 桌面会话（`WAYLAND_DISPLAY` 已设置）时，无需任何额外后端代码即可直接切换至原生 Wayland（`WaylandEgl` → `WaylandShm`），缺少运行时库或非 Wayland 环境则自动回退至 X11。

---

## 6. 运行官方示例程序（Demo）与 `MacNotes` 实战参考应用

仓库内置两个开箱即跑的桌面示例：用于全面检索控件与渲染API 特性的 14 页交互式展示台 **`samples/MacUI.Sharp.Demo`**，以及面向真实生产架构的三栏笔记应用 **`samples/MacNotes`**。

### 6.1 14 页交互式控件示例（`samples/MacUI.Sharp.Demo`）

**`samples/MacUI.Sharp.Demo`** 完整展示了全部 **125 个控件**、中英文实时切换、经典 Sequoia 与 Liquid Glass 双风格、8 种系统强调色、实验性神奇最小化效果、内置 `F12` 开发者工具以及实时性能浮窗。

![MacUI.Sharp 示例程序主界面（浅色液态玻璃风格）](/images/studio-overview-light.png)

```bash
# 1. 启动 14 页交互式桌面窗口（-f 可替换为 net48 / net8.0 / net9.0 / net10.0 / net11.0）
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0

# 2. 指定深色模式、经典风格、英文界面，并直接打开 Pro Studio 页与 F12 开发者工具
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --theme dark --style classic --lang en --page prostudio --devtools

# 3. 在 Linux Wayland 桌面上启用原生 Wayland 会话运行
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --wayland

# 4. 离屏导出单页 2x Retina PNG 截图（不打开窗口，适合 CI 校验或文档配图）
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --theme dark --style glass --page overview --screenshot out/showcase.png

# 5. 批量导出全部 14 页 2x Retina 截图，或导出 Genie 神奇效果演示图
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --screenshot-all out/gallery
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --screenshot-genie out/genie.png
```

#### 常用 Demo CLI 参数速查

| 参数 | 可选值 / 用法 | 说明 |
| :--- | :--- | :--- |
| `--theme` | `light` \| `dark` | 初始浅色或深色外观（默认 `light`） |
| `--style` | `classic` \| `glass` | 经典 Sequoia 或 Liquid Glass 液态玻璃风格（默认 `glass`） |
| `--lang` | `zh` \| `en` | 初始界面语言（默认 `zh`） |
| `--page` | `overview` \| `prostudio` \| `buttons` \| `inputs` \| `menus` \| `selectors` \| `pickers` \| `feedback` \| `navigation` \| `datagrid` \| `charts` \| `workspace` \| `layouts` \| `glass` | 启动后直接打开指定示例页 |
| `--devtools` | 开关参数 | 启动后立即展开内置 `F12` 开发者工具面板 |
| `--wayland` | 开关参数（Linux） | 在 Linux Wayland 桌面会话中优先启用原生 Wayland 后端 |
| `--screenshot` | `<path.png>` | 无头离屏导出当前页面的 2x Retina PNG 截图并退出 |
| `--screenshot-all` / `--screenshot-genie` | `<dir>` / `<path.png>` | 批量导出全部 14 页 2x 截图 / 导出 Genie 神奇效果形变图 |
| `--accent` | `blue` \| `purple` \| `pink` \| `red` \| `orange` \| `yellow` \| `green` \| `graphite` | 初始系统强调色 |
| `--perf-mode` / `--fps` / `--show-hud` | `high`/`balanced`/`powersaver`、`auto`/`unlimited`/`60`… | 调整性能档位、动画帧率策略或显示右下角实时性能浮窗 |
| `--genie` / `--scale-effect` | 开关参数 | 预开启实验性神奇效果或缩放最小化过渡动画 |
| `--software` / `--vulkan` | 开关参数 | 强制使用 CPU 软件渲染API，或启用 Vulkan 探测 |

### 6.2 真实三栏桌面参考应用：`MacNotes`（`samples/MacNotes`）

如果你希望参考真实桌面生产力软件的工程分层与交互组织，可以直接运行仓库内置的三栏仿 Apple Notes Markdown 笔记应用 **`samples/MacNotes`**：

```bash
# 启动 MacNotes 三栏桌面应用（同样支持 net48 / net8.0 / net9.0 / net10.0 / net11.0）
dotnet run --project samples/MacNotes/MacNotes.csproj -f net10.0

# 搭配深色液态玻璃主题并立即展开内置 F12 开发者工具
dotnet run --project samples/MacNotes/MacNotes.csproj -f net10.0 -- --theme dark --style glass --devtools
```

`samples/MacNotes` 完整演示了一套可直接落地的现代桌面应用架构：

- **经典三栏工作区**：左侧文件夹与标签侧边栏、中间可搜索笔记列表、右侧拆分式 Markdown 编辑器与实时语法高亮 `MacMarkdownView` 预览。
- **MVVM、撤销重做与零反射持久化**：基于 `MacNotesViewModel` 与 `MacUndoHistory` 管理编辑状态，使用零反射、NativeAOT 安全的 JSON 自动保存（`NoteStore`）与 `MacWindowManager` 独立多窗口弹出编辑。
- **实时外观与完整质量校验**：支持运行时 OKLCH 自定义主题、中英文即时切换、内置 `F12` 开发者工具及无头 2x Retina 截图导出；同时纳入 5-TFM 无头端到端回归，并与 `V0.9-RC4` 新增的 **500 轮内存泄漏与压力验证套件**共同守卫长时间桌面运行的资源回收与渲染稳定性（详见[无头自动化测试与内置 F12 开发者工具](./headless-and-devtools.md)与[API 稳定性、打包规范与多目标支持矩阵](../development/api-stability-and-packaging.md)）。

---

## 下一步

- 阅读 [统一快捷封装指南](./unified-helpers.md)，系统了解 `MacApp`、`MacConfig`、`MacMessage`、`MacNotification`、`MacModal` 与 `MacDispatcher` 的日常用法。
- 阅读 [无头自动化测试与内置 F12 开发者工具](./headless-and-devtools.md)，掌握零显示服务器 CI 自动化测试、离屏 Skia 渲染API 黄金 PNG 差分与运行期 `F12` 调试工具。
- 阅读 [桌面平台能力、NativeAOT 与项目脚手架](./v02-platform-and-dx.md)，了解原生文件选择器、文件拖放、多窗口管理、快捷键、无障碍与轻量 MVVM 绑定。
- 查阅 [125 控件百科指南](./controls-guide.md)，快速检索全部内置控件与属性示例。
- 阅读 [主题、液态玻璃与多语言](./theming-and-liquid-glass.md)，定制主题配色、毛玻璃材质与多语言词典。
- 阅读 [性能模式、帧率解锁与渲染优化](./performance-and-frame-rate.md)，了解三档性能配置、持久 GPU 保留层局部重绘与帧率控制。
- 阅读 [专业控件与实验性 Genie 效果](./pro-controls-and-genie.md) 与 [企业表格、树与图表](./enterprise-data-and-charts.md)，了解代码编辑器、系统托盘、十万行虚拟表格与内置图表。
- 深入 [核心架构与渲染API](../development/architecture.md)、[Win32 与 Linux 平台后端](../development/platform-backends.md)、[自定义控件与测试指南](../development/custom-controls.md) 或 [API 稳定性、打包规范与多目标支持矩阵](../development/api-stability-and-packaging.md)。
- 遇到环境依赖或部署问题时，可随时查看 [常见问题与排错手册](../help/faq-and-troubleshooting.md)。
