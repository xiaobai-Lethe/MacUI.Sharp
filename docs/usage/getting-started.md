# 快速上手指南 (Getting Started)

本指南将帮助你在 5 分钟内完成 **MacUI.Sharp** 的项目接入，在 **Windows** 或 **Linux** 上分别面向 **`.NET Framework 4.8`** 与 **`.NET 8 / 9 / 10 / 11`** 构建首个苹果风格桌面应用，并了解如何配置无边框窗口、按需渲染节能（`RenderOnDemand`）、实验性 macOS 神奇最小化效果、GPU 呈现后端与运行 14 页双语 125 控件 Showcase Demo。

---

## 1. 环境准备

| 平台 | 编译与运行环境要求 |
| :--- | :--- |
| **Windows 10 / 11** | 安装 .NET 8 / 9 / 10 / 11 SDK（支持多目标编译 `net48` 无需额外安装 .NET 4.8 Developer Pack）；运行 `net48` 可执行文件需 Windows 内置 .NET Framework 4.8 运行时 |
| **Linux (Ubuntu / Fedora / Arch)** | 安装 .NET 8–11 SDK；运行桌面窗口需 `libx11-6`、`libfontconfig1`、`libfreetype6`、`libegl1` / `libgl1` 及 CJK 字体包（详见[常见问题与排错手册](../help/faq-and-troubleshooting.md)） |

---

## 2. 项目引用配置

### 2.1 在 `.NET 8 / 9 / 10 / 11` 项目中使用

新建控制台或桌面可执行项目（`<OutputType>Exe</OutputType>` 或 Windows 下 `<OutputType>WinExe</OutputType>`），引用以下核心程序集：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\src\MacUI.Sharp\MacUI.Sharp.csproj" />
    <ProjectReference Include="..\src\MacUI.Sharp.Skia\MacUI.Sharp.Skia.csproj" />
    <ProjectReference Include="..\src\MacUI.Sharp.Win32\MacUI.Sharp.Win32.csproj" />
    <ProjectReference Include="..\src\MacUI.Sharp.Linux\MacUI.Sharp.Linux.csproj" />
  </ItemGroup>
</Project>
```

### 2.2 在 `.NET Framework 4.8`（`net48`）项目中使用

如果你需要将同一份应用代码同时编译到 `.NET Framework 4.8` 与 `.NET 8–11`，建议使用 SDK-style `.csproj` 多目标配置，并在 `net48` 下显式指定 `<PlatformTarget>x64</PlatformTarget>`（或 `<Prefer32Bit>false</Prefer32Bit>`）以确保原生 `libSkiaSharp.dll` 与 ANGLE DLL 架构一致：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFrameworks>net48;net8.0;net9.0;net10.0;net11.0</TargetFrameworks>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <Prefer32Bit>false</Prefer32Bit>
  </PropertyGroup>

  <ItemGroup Condition="'$(TargetFramework)' == 'net48'">
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net48" PrivateAssets="all" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\src\MacUI.Sharp\MacUI.Sharp.csproj" />
    <ProjectReference Include="..\src\MacUI.Sharp.Skia\MacUI.Sharp.Skia.csproj" />
    <ProjectReference Include="..\src\MacUI.Sharp.Win32\MacUI.Sharp.Win32.csproj" />
    <ProjectReference Include="..\src\MacUI.Sharp.Linux\MacUI.Sharp.Linux.csproj" />
  </ItemGroup>
</Project>
```

---

## 3. 编写你的第一个 MacUI.Sharp 应用

下面的 `Program.cs` 无需任何平台条件编译即可同时在 Windows 与 Linux、`.NET 4.8` 与 `.NET 8–11` 上运行：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;

namespace MyFirstMacApp;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // 1. 按运行时操作系统选择原生平台宿主
        using IPlatformHost host = PlatformInfo.IsWindows
            ? new Win32PlatformHost()
            : new LinuxPlatformHost();

        // 2. 配置苹果无边框窗口参数
        var windowOptions = new MacWindowOptions
        {
            Title = "MacUI.Sharp 入门示例",
            Width = 960,
            Height = 640,
            MinWidth = 640,
            MinHeight = 420,
            BorderlessCustomChrome = true,
            Resizable = true,
            StartCentered = true,
            TitleBarHeight = 52
        };

        // 3. 配置 GPU 自动探测、按需渲染节能与降级策略
        var platformOptions = new MacPlatformOptions
        {
            EnableDriverBlacklist = true,
            EnablePerMonitorDpi = true,
            RenderOnDemand = true,
            TargetFps = 60
        };

        using IPlatformWindow window = host.CreateWindow(windowOptions, platformOptions);

        // 4. 创建 MacWindowRoot 与初始主题（支持 Classic 与 LiquidGlass）
        var root = new MacWindowRoot
        {
            Theme = MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
        };
        root.TitleBar.Title = "MacUI.Sharp 入门示例";
        root.TitleBar.Subtitle = $"{host.PlatformName} · {window.ActiveBackend}";

        // 5. 构建左侧边栏 + 右侧主内容卡片
        var sidebar = new MacSidebar()
            .AddItem(new MacSidebarItem("home", "概览", MacIconGlyph.Overview, Section: "工作区"))
            .AddItem(new MacSidebarItem("style", "外观与材质", MacIconGlyph.Palette, Badge: "NEW", Section: "工作区"))
            .AddItem(new MacSidebarItem("settings", "系统设置", MacIconGlyph.Settings, Section: "偏好"));

        var greeting = new MacLabel("你好，macOS 桌面美学！", MacTypographyRole.Title1);
        var counterLabel = new MacLabel("点击计数：0", MacTypographyRole.Body) { IsSecondary = true };
        int count = 0;

        var primaryBtn = new MacPushButton("点击 +1", MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Sparkles
        };
        primaryBtn.Clicked += () =>
        {
            count++;
            counterLabel.Text = $"点击计数：{count}";
        };

        var darkSwitch = new MacSwitch { IsOn = false };
        darkSwitch.Toggled += isDark =>
        {
            root.Theme = root.Theme.WithMode(isDark ? MacThemeMode.Dark : MacThemeMode.Light);
        };

        var glassSwitch = new MacSwitch { IsOn = true };
        glassSwitch.Toggled += isGlass =>
        {
            root.Theme = root.Theme.WithStyle(isGlass ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
        };

        var card = new MacCard
        {
            Padding = new MacThickness(20),
            Content = new MacStackPanel(MacOrientation.Vertical, spacing: 14)
                .AddRange(
                    greeting,
                    counterLabel,
                    new MacStackPanel(MacOrientation.Horizontal, spacing: 12)
                        .AddRange(
                            primaryBtn,
                            new MacLabel("深色模式"), darkSwitch,
                            new MacLabel("Liquid Glass"), glassSwitch))
        };

        var split = new MacResizablePane
        {
            PaneWidth = 228f,
            MinPaneWidth = 180f,
            MaxPaneWidth = 320f,
            SidePane = sidebar,
            MainContent = new MacStackPanel(MacOrientation.Vertical, spacing: 16)
                .WithPadding(24)
                .Add(card)
        };

        root.Content = split;
        root.AttachPlatformWindow(window);

        // 6. 运行原生消息循环直至窗口关闭
        host.Run(window);
    }
}
```

---

## 4. `MacWindowOptions` 与 `MacPlatformOptions` 配置详解

### `MacWindowOptions`

| 属性 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `Title` | `"MacUI.Sharp"` | 窗口系统任务栏标题 |
| `Width` / `Height` | `1120` / `740` | 初始逻辑客户区宽高（DIP） |
| `MinWidth` / `MinHeight` | `640` / `420` | 最小缩放限制（DIP） |
| `BorderlessCustomChrome` | `true` | 开启原生无边框自绘模式，由 `MacTitleBar` 接管交通灯与标题栏拖动 |
| `Resizable` | `true` | 允许拖动窗口边缘与四角缩放 |
| `StartCentered` | `true` | 启动时自动在主显示器工作区居中 |
| `TitleBarHeight` | `52` | 顶部苹果统一标题栏高度（DIP） |
| `TransitionOptions` | `new MacWindowTransitionOptions()` | 实验性窗口最小化/恢复过渡效果（`MacWindowMinimizeEffect.None / Genie / Scale`、时长 `DurationMs` 与网格密度） |

### `MacPlatformOptions`

| 属性 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `PreferredBackends` | 空数组（使用平台默认优先级） | 自定义 GPU/CPU 呈现器尝试顺序；例如传 `new[] { RenderBackendType.Software }` 可强制纯 CPU 软件渲染 |
| `EnableVulkan` | `false` | 开启时在降级至 `Software` 前探测本机 Vulkan 运行时 |
| `EnableDriverBlacklist` | `true` | 自动拦截 `llvmpipe`、`SVGA3D`、`softpipe`、`Microsoft Basic Render Driver` 等问题驱动并安全降级至软件渲染 |
| `AdditionalBlacklistedRenderers` | 空数组 | 追加业务自定义需要跳过的显卡渲染器名称关键字 |
| `TargetFps` | `60` | 活动动画期间的帧率上限（`15–240`）；设为 `<= 0` 时在 Windows 上自动匹配主显示器原生刷新率（60 / 120 / 144 / 240 Hz） |
| `RenderOnDemand` | `true` | 启用保留式按需渲染：当界面无脏区失效且无活动弹簧动画时，消息循环进入低功耗空闲休眠（零空转重绘） |
| `EnablePerMonitorDpi` | `true` | 在 Windows 上启用 Per-Monitor V2 高分屏感知 |

---

## 5. 运行官方 14 页双语 Showcase Demo 与离屏截图导出

仓库自带功能完备的交互式展示程序 `samples/MacUI.Sharp.Demo`，以 **14 个全景分类页面** 完整呈现全部 **125 个苹果原生控件**、中/英双语热切换（`MacLocalization`）、Classic / Liquid Glass 双代际切换、8 种苹果强调色、实验性 macOS 神奇最小化效果（Genie Effect）以及实时后端诊断信息。

![MacUI.Sharp Studio 14 页全景工作台（浅色液态玻璃）](/images/studio-overview-light.png)

```bash
# 1. 启动 14 页中文交互式桌面窗口（默认中文 zh-CN，可替换 -f 为 net48 / net8.0 / net9.0 / net10.0 / net11.0）
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0

# 2. 以英文界面启动，并预开启实验性 macOS 神奇最小化效果，直接打开 Pro Studio 实验室页
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --lang en --genie --page prostudio

# 3. 预开启 Scale 缩放最小化效果，或强制以 CPU 软件模式启动（便于虚拟机/驱动排查）
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --scale-effect
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --software

# 4. 无头离屏导出 2x Retina PNG 截图（不打开窗口，适用于 CI 视觉回归或文档配图）
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --theme dark --style glass --screenshot out/showcase.png

# 5. 一键离屏批量导出全部 14 页 2x Retina PNG，或导出 Genie Effect 形变演示图
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --screenshot-all out/gallery
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --screenshot-genie out/genie.png
```

常用 CLI 选项：`--lang`（`zh` / `en`）、`--theme`（`light` / `dark`）、`--style`（`classic` / `glass`）、`--accent`（`blue` / `purple` / `pink` / `red` / `orange` / `yellow` / `green` / `graphite`）、`--page`（`overview` / `prostudio` / `buttons` / `inputs` / `menus` / `selectors` / `pickers` / `feedback` / `navigation` / `datagrid` / `charts` / `workspace` / `layouts` / `glass`）、`--genie`、`--scale-effect`、`--software`、`--vulkan`。

---

## 下一步

- 浏览 [125 控件百科指南](./controls-guide.md)，查阅全部 13 大类控件与核心引擎的实战代码片段。
- 探索 [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md)，上手代码编辑器、属性检查器、SVG 图标、系统托盘与神奇最小化动画。
- 了解 [主题系统与 Liquid Glass 材质指南](./theming-and-liquid-glass.md)，定制专属强调色、玻璃质感、国际化词典与 Skia 资源缓存。
- 查阅 [企业级数据网格、层级树与图表指南](./enterprise-data-and-charts.md)，掌握十万行虚拟表格与六合一原生图表。
- 阅读 [自定义控件开发指南](../development/custom-controls.md)，打造业务专属的苹果风格组件。
