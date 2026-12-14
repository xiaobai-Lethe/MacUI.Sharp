# 桌面平台能力、NativeAOT 与项目脚手架

本文全面介绍 **MacUI.Sharp（V0.7-RC4 / `0.7.0-rc.4`）** 面向 **Windows（Win32）** 与 **Linux（X11 + 原生 Wayland）** 的桌面原生能力、一键安装聚合包与 NativeAOT / 裁剪部署链路、多屏发现与窗口尺寸/提醒控制、Windows 11 贴靠布局与跨窗 OS 浮层、富格式剪贴板与双向拖放、现代原生文件对话框、高分屏系统托盘、生产级 Linux 原生 Wayland / X11 双后端与无头合成器实机冒烟、图形渲染API自愈升级、无障碍访问、轻量 MVVM 绑定以及官方 `dotnet new` 项目脚手架模板（含 `--aot` 选项）。

> 所有核心 API 均同时兼容 **`.NET Framework 4.8`** 与 **`.NET 8 / 9 / 10 / 11`**，并可在无头自动化测试环境中安全运行；NativeAOT 与 IL 裁剪支持适用于 **`.NET 8–11`**。

---

## 目录

1. [一键桌面包与 NativeAOT / 裁剪部署](#_1-一键桌面包与-nativeaot-裁剪部署)
2. [多显示器发现、高级窗口控制与尺寸提醒能力](#_2-多显示器发现、高级窗口控制与尺寸提醒能力)
3. [Windows 11 贴靠布局与 OS 顶层浮层弹窗](#_3-windows-11-贴靠布局与-os-顶层浮层弹窗)
4. [富格式剪贴板与双向拖放](#_4-富格式剪贴板与双向拖放)
5. [原生文件选择器、多窗口管理与关闭拦截](#_5-原生文件选择器、多窗口管理与关闭拦截)
6. [系统托盘、窗口外观集成、原生子控件嵌入与快捷键](#_6-系统托盘、窗口外观集成、原生子控件嵌入与快捷键)
7. [Linux 原生 Wayland、X11 深度交互与无头合成器冒烟](#_7-linux-原生-wayland、x11-深度交互与无头合成器冒烟)
8. [图形渲染API升级、局部重绘与无障碍访问](#_8-图形渲染api升级、局部重绘与无障碍访问)
9. [零样板 MVVM 绑定与异步校验](#_9-零样板-mvvm-绑定与异步校验)
10. [官方项目脚手架模板与 NativeAOT 选项](#_10-官方项目脚手架模板与-nativeaot-选项)

---

## 1. 一键桌面包与 NativeAOT / 裁剪部署

### 1.1 `MacUI.Sharp.Desktop` 一键安装与 `MacDesktopApp.Create()`

开发桌面应用无需分别手动安装 4 个底层 NuGet 包。只需安装聚合包 **`MacUI.Sharp.Desktop`**，即可一次性引入 `MacUI.Sharp` 核心框架、`MacUI.Sharp.Skia` 渲染API以及 `MacUI.Sharp.Win32` / `MacUI.Sharp.Linux` 原生平台后端：

```bash
dotnet add package MacUI.Sharp.Desktop --version 0.7.0-rc.4
```

应用入口推荐使用 **`MacDesktopApp.Create()`**（或在现有 `MacAppBuilder` 上链式调用 `.UseDesktopPlatform()`）：

```csharp
using System;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Theme;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        MacDesktopApp.Create()
            .UseTitle("MacUI.Sharp Studio", "V0.7-RC4 · Windows & Linux")
            .UseSize(1080, 700, minWidth: 720, minHeight: 480)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseContent(root => new MacLabel($"当前渲染后端：{root.ActiveBackendLabel}"))
            .Run();
    }
}
```

底层机制：
- **零反射平台引导**：`MacDesktopApp` 通过 `MacPlatformRegistry` 与 `.NET 8+` `[ModuleInitializer]` 静态注册当前操作系统的平台宿主工厂，完全不依赖运行时反射探测程序集；
- **对端后端自动裁除**：在 `.NET 8–11` 上通过直接判断 `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()`，ILLink 与 NativeAOT 在发布 `win-x64` 时会自动裁剪掉 Linux 后端代码，发布 `linux-x64` 时自动裁剪掉 Win32 后端代码；
- **`.NET Framework 4.8` 同步兼容**：在 `net48` 上同样直接调用 `MacDesktopApp.Create()` 即可按运行平台绑定宿主（更多快捷入口见[统一工具类与快捷入口](./unified-helpers.md)）。

### 1.2 NativeAOT (`PublishAot`) 与 IL 裁剪 (`PublishTrimmed`)

`V0.7-RC4` 全仓核心库与桌面平台后端均标记 `IsTrimmable=true`、`IsAotCompatible=true`。Win32 互操作（含 Vista+ COM 文件对话框、OLE 富格式拖放、任务栏进度/角标、UIA、高分屏托盘）与 Linux 互操作（X11 Xdnd / XInput2 / D-Bus SNI 托盘 / 原生 Wayland 全协议栈）均采用手工 vtable 与零反射 P/Invoke 实现，并已在 Windows 与 Linux 双平台 CI 中接入覆盖 Series 0.7 平台能力与 Skia 渲染API 的 `MacUI.Sharp.AotSmoke` 实机 `PublishAot=true` 发布冒烟门禁。

在 `.NET 8–11` 项目的 `.csproj` 中启用 NativeAOT 或自包含裁剪：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <PublishAot>true</PublishAot>
    <InvariantGlobalization>false</InvariantGlobalization>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="MacUI.Sharp.Desktop" Version="0.7.0-rc.4" />
  </ItemGroup>
</Project>
```

发布原生可执行文件：

```bash
# Windows x64 NativeAOT 发布（需已安装 Visual Studio C++ 桌面构建工具）
dotnet publish -c Release -r win-x64

# Linux x64 NativeAOT 发布（需已安装 clang / zlib1g-dev 开发包）
dotnet publish -c Release -r linux-x64

# 若仅需裁剪发布而非 NativeAOT，可将 <PublishAot> 替换为：
# dotnet publish -c Release -r win-x64 --self-contained true -p:PublishTrimmed=true
```

---

## 2. 多显示器发现、高级窗口控制与尺寸提醒能力

### 2.1 多显示器查询（`MacScreen`、`Win32ScreenProvider`、`X11ScreenProvider` 与 `WaylandScreenProvider`）

平台宿主启动时会自动向 **`MacScreen`** 注册对应的原生多屏提供程序，实时枚举物理显示器边界、可用工作区、逐屏 DPI 缩放与刷新率；在无头测试环境中自动返回 `1920×1080 @ 60Hz` 安全兜底描述：

- **Windows（`Win32ScreenProvider`）**：通过 `EnumDisplayMonitors`、`GetMonitorInfoW`、Windows 8.1+ `shcore!GetDpiForMonitor` 与 `EnumDisplaySettingsExW` 精确获取混搭多屏各自的 DPI 缩放因子与原生刷新率；
- **Linux X11（`X11ScreenProvider`）**：通过 XRandR 1.5 枚举多显示器拓扑与每路输出活跃 CRTC 模式的真实刷新率，并暴露 **`X11ScreenProvider.ScreensChanged`** 静态事件实时响应显示器热插拔与模式变更；
- **Linux 原生 Wayland（`WaylandScreenProvider`）**：对接 `WaylandOutputManager` 与 `wl_output` v4（含分数倍缩放信息），并通过 `wl_surface::enter` 追踪窗口所在物理输出。

```csharp
using System;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

foreach (MacScreenInfo screen in MacScreen.AllScreens)
{
    Console.WriteLine(
        $"{screen.DeviceName} | 主屏={screen.IsPrimary} | " +
        $"物理边界={screen.Bounds.Width}x{screen.Bounds.Height} | " +
        $"逻辑尺寸={screen.LogicalSize.Width:0}x{screen.LogicalSize.Height:0} | " +
        $"DPI={screen.DpiScale:0.00}x | {screen.RefreshRateHz}Hz");
}

// 查询当前窗口或指定屏幕坐标所在的显示器
MacScreenInfo current = MacScreen.FromWindow(root.AttachedWindow);
MacScreenInfo atPoint = MacScreen.FromPoint(new MacPoint(100f, 100f));
```

### 2.2 高级窗口控制（`IAdvancedWindowCapability`）

桌面原生窗口（`Win32Window`、`X11Window` 与 `WaylandWindow`）均实现了 **`IAdvancedWindowCapability`**，支持窗口几何定位、无边框真全屏、置顶、任务栏显隐、透明度、鼠标点击穿透以及最小化/最大化按钮约束：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

if (root.AttachedWindow is IAdvancedWindowCapability adv)
{
    adv.Position = new MacPoint(120f, 80f);
    adv.Resize(1120, 720);
    adv.TopMost = true;
    adv.WindowOpacity = 0.96f;
    adv.CanMinimize = true;
    adv.CanMaximize = true;
    adv.SetFullscreen(true);  // 切换无边框显示器全屏（也可通过 root.SetFullscreen(true)）
}
```

### 2.3 窗口闪烁提醒、任务栏叠加角标与最大尺寸约束（`IWindowAttentionCapability`、`IWindowSizeConstraintsCapability` 与 `MacWindowManager` 辅助方法）

Series 0.7 新增了两组标准化的跨平台窗口能力接口，并在 **`MacWindowManager`** 中提供了直接接收 `MacWindowRoot` 或 `IPlatformWindow` 的静态辅助方法，无需在业务代码中手写接口转型与空指针判断：

| 能力接口 / 静态辅助入口 | 核心成员 | Windows（`Win32Window`）实现 | Linux X11（`X11Window`）实现 |
| :--- | :--- | :--- | :--- |
| **`IWindowAttentionCapability`** | `FlashWindow(mode, count)`<br>`SetTaskbarOverlayIcon(badgeIcon, description)` | 调用 `FlashWindowEx` 按 `MacWindowFlashMode` 闪烁标题栏/任务栏；通过 `ITaskbarList3::SetOverlayIcon` 显示 16–24px 任务栏叠加角标，并监听 `TaskbarButtonCreated` 在 `explorer.exe` 重启后自动恢复角标与进度 | 发送 EWMH `_NET_WM_STATE` + `_NET_WM_STATE_DEMANDS_ATTENTION` 客户端消息触发面板高亮提醒；`SetTaskbarOverlayIcon` 安全缓存状态且不抛异常 |
| **`IWindowSizeConstraintsCapability`** | `int MaxWidth { get; set; }`<br>`int MaxHeight { get; set; }` | 接入 `WM_GETMINMAXINFO` 精确限制用户拖拽与窗口缩放上限（逻辑 DIP，自动按 DPI 换算，`0` 表示不限） | 同步写入 X11 `WM_NORMAL_HINTS` 的 `PMaxSize` 标志位；若当前窗口超出新上限则立即收缩同步 |
| **`MacWindowManager` 跨平台辅助** | `FlashWindow(...)`<br>`SetTaskbarOverlayIcon(...)`<br>`SetMaxWindowSize(...)`<br>`GetMaxWindowSize(...)` | 同时提供 `MacWindowRoot?` 与 `IPlatformWindow?` 双重载；在无头测试或未实现该能力的窗口上安全返回 `false` / `(0, 0)` | 与 Windows 完全一致的调用方式，保障双平台代码对称可移植 |

`MacWindowFlashMode` 支持五种闪烁策略：`Stop`（立即停止闪烁）、`Caption`（仅标题栏）、`Tray`（仅任务栏按钮）、`All`（标题栏与任务栏同时闪烁指定次数）以及 `UntilForeground`（持续闪烁直至窗口回到前台，默认值）。

#### 方式 A：推荐通过 `MacWindowManager` 统一辅助方法调用

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

// 1. 请求任务栏 / 窗口提醒闪烁（闪烁 3 次或直至用户切回前台）
bool flashed = MacWindowManager.FlashWindow(root, MacWindowFlashMode.UntilForeground, count: 3);

// 需要主动停止闪烁时：
MacWindowManager.FlashWindow(root, MacWindowFlashMode.Stop);

// 2. 设置与清除任务栏叠加角标（badgeIcon 为 null 时清除）
MacImageSource activeBadge = MacImageSource.CreateGradientBitmap(
    24,
    24,
    MacColor.FromHex("#34C759"),
    MacColor.FromHex("#0D9488"),
    "taskbar-badge-active");

MacWindowManager.SetTaskbarOverlayIcon(root, activeBadge, description: "同步进行中");
// 任务完成后清除角标：
MacWindowManager.SetTaskbarOverlayIcon(root, badgeIcon: null);

// 3. 动态设置与查询最大窗口逻辑尺寸（单位 DIP；传 0 表示解除对应轴上限）
MacWindowManager.SetMaxWindowSize(root, maxWidth: 1440, maxHeight: 960);
(int currentMaxW, int currentMaxH) = MacWindowManager.GetMaxWindowSize(root);

// 恢复为无最大尺寸限制：
MacWindowManager.SetMaxWindowSize(root, maxWidth: 0, maxHeight: 0);
```

#### 方式 B：创建窗口时预设上限或直接操作底层能力接口

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;

// 打开子窗口时直接通过 MacWindowOptions 指定最大尺寸约束
MacManagedWindow compactTool = MacWindowManager.Open(
    new MacWindowOptions
    {
        Title = "紧凑检查器",
        Width = 480,
        Height = 420,
        MinWidth = 360,
        MinHeight = 280,
        MaxWidth = 640,
        MaxHeight = 760
    },
    toolRoot => new MacLabel("宽度被限制在 360–640 DIP，高度限制在 280–760 DIP"),
    owner: mainRoot);

// 也可在需要细粒度控制时直接模式匹配底层能力接口
if (compactTool.Window is IWindowSizeConstraintsCapability sizeCaps)
{
    sizeCaps.MaxWidth = 720;
    sizeCaps.MaxHeight = 0; // 高度放开不限
}

if (compactTool.Window is IWindowAttentionCapability attentionCaps)
{
    attentionCaps.FlashWindow(MacWindowFlashMode.Tray, count: 2);
}
```

> 官方 Studio Demo 的 **`WorkspacePage`（工作区页面）** 内置了完整的交互式平台控制面板，可一键实测 `FlashWindow`、`SetTaskbarOverlayIcon`、`SetMaxWindowSize` / `GetMaxWindowSize` 以及 `MacScreen` 多显示器实时遥测。

---

## 3. Windows 11 贴靠布局与 OS 顶层浮层弹窗

### 3.1 Windows 11 贴靠布局（`MacWindowRoot.EnableSnapLayoutHitTest` 与 `MacHitTestResult.MaximizeButton`）

在 Windows 11 上，自绘无边框窗口通常容易失去系统原生的 **Snap Layouts（贴靠布局分屏浮窗）**。MacUI.Sharp 在 V0.7 系列中打通了完整的非客户区最大化按钮命中协议：

- **`MacWindowRoot.EnableSnapLayoutHitTest`**（默认 `true`）：当窗口允许缩放与最大化、未处于全屏/最小化状态且无模态浮层遮挡标题栏时，`MacWindowRoot.HitTestWindowChrome(MacPoint)` 会在鼠标位于绿色最大化/缩放交通灯按钮上时返回 **`MacHitTestResult.MaximizeButton`**；
- **Win32 `HTMAXBUTTON` 与交通灯悬停联动**：`Win32Window` 在 `WM_NCHITTEST` 中将 `MacHitTestResult.MaximizeButton` 映射为原生 `HTMAXBUTTON`，使鼠标悬停于绿色交通灯约 0.5 秒时由系统自动弹出 Windows 11 Snap Layouts 分屏菜单；同时拦截 `WM_NCMOUSEMOVE` / `WM_NCMOUSELEAVE` 同步调用 `MacWindowRoot.SetOsMaximizeButtonHover(bool)`，让交通灯组悬停图标始终保持无缝亮起与点击反馈。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Desktop;

MacDesktopApp.Create()
    .UseTitle("Snap Layouts 示例")
    .UseSize(1080, 700)
    .ConfigureWindow((root, window) =>
    {
        // 默认已为 true；若某个固定工具窗口不希望触发 Win11 贴靠布局，可显式关闭：
        root.EnableSnapLayoutHitTest = true;

        // 若自定义了完全定制的标题栏命中测试，也可在自定义最大化按钮区域返回 MaximizeButton：
        // window.HitTestCallback = dipPoint =>
        //     customMaxBtn.Bounds.Contains(dipPoint)
        //         ? MacHitTestResult.MaximizeButton
        //         : root.HitTestWindowChrome(dipPoint);
    })
    .UseContent(root => BuildMainView(root))
    .Run();
```

### 3.2 OS 顶层浮层弹窗窗口（Win32 / X11 / 原生 Wayland `xdg_popup`）

传统自绘框架中的右键菜单、下拉列表与 Tooltip 一旦超出主窗口客户区就会被生硬裁切。MacUI.Sharp 通过 **`IOsPopupWindow`** 与 **`IOsPopupHostCapability`** 打通了跨窗体 OS 顶层浮层窗口，现已全面覆盖 Windows 与 Linux 双后端：

- **Windows（`Win32OsPopupWindow`）**：基于 `WS_POPUP | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED` 分层无边框窗口，接入 Windows 8.1+ `GetDpiForMonitor` 逐屏 DPI 缩放，通过 Skia 预乘 Alpha BGRA 位图与 `UpdateLayeredWindow`（`ULW_ALPHA`）合成，支持真正超出主窗边界的圆角毛玻璃与柔和投影，且不抢夺主窗焦点；
- **Linux X11（`X11OsPopupWindow`）**：基于 32-bit ARGB `override_redirect` 顶层浮层窗口，支持指针捕获（Pointer Grab）、`XShape` 非矩形裁剪/输入区域以及 `X11CursorThemeHelper` 高分屏主题光标，软件光栅化预乘 BGRA 并自动抑制次像素彩边；
- **Linux 原生 Wayland（`WaylandOsPopupWindow`）**：基于原生 **`xdg_popup`**、**`xdg_positioner`**（支持锚点、重力与 `slide_x` / `slide_y` / `flip` 防溢出约束）与双缓冲预乘 ARGB8888 **`wl_shm`** 呈现，同样支持离线/无头单元测试模式；
- **自动溢出升级与显式开启**：当非模态浮层超出主窗口边界时，`MacPopupLayer` 会自动将其托管到 OS 顶层浮层窗口；也可通过 `MacPopupOptions.UseNativeTopLevelWindow = true` 显式指定始终使用 OS 顶层浮层：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;

var popupCard = new MacCard("独立 OS 浮层", "可自然延伸至主窗口边界之外")
{
    Content = new MacLabel("Windows 分层窗 / X11 ARGB / Wayland xdg_popup 自动适配。")
}.WithSize(300f, 128f);

MacPopupEntry entry = root.PopupLayer.Open(
    popupCard,
    anchor: triggerButton.Bounds,
    options: new MacPopupOptions
    {
        Placement = MacPopupPlacement.BottomStart,
        Offset = 6f,
        LightDismiss = true,
        CloseOnEscape = true,
        UseNativeTopLevelWindow = true
    });
```

---

## 4. 富格式剪贴板与双向拖放

### 4.1 富格式剪贴板（`IRichClipboard` 与 `MacDataObject`：`HTML`、`RTF`、`PNG` 与自定义格式）

`IRichClipboard` 继承自 `IMacClipboard`，在保持纯文本完全向后兼容的基础上，通过统一载荷容器 **`MacDataObject`** 与格式常量 **`MacDataFormats`**（`Text`、`Html`、`Rtf`、`ImagePng`、`Files`）原生支持多格式并发读写：

- **Windows（`Win32Clipboard`）**：完整读写 `CF_UNICODETEXT`、`HTML Format`（`CF_HTML` 标准头编解码）、`Rich Text Format`（`RTF`）、`PNG` + `CF_DIB` / `CF_DIBV5` 图像、`CF_HDROP` 文件列表以及任意注册自定义格式；内置 6 次递增退避的 `OpenClipboard` 锁竞争重试机制，显著提升在开启剪贴板历史、远程桌面或第三方剪贴板工具时的稳定性；
- **Linux X11（`X11Clipboard`）**：完整实现 ICCCM / Freedesktop **`CLIPBOARD`** 与 **`PRIMARY`**（鼠标中键粘贴）双选区，原生支持 `text/plain`、`text/html`、`text/rtf`、`image/png`、`text/uri-list` / `x-special/gnome-copied-files`、超过 256 KB 载荷的**双向 `INCR` 分块增量传输**、`TIMESTAMP` 请求以及窗口关闭前的 **`SAVE_TARGETS`** 剪贴板管理器移交（防止退出后剪贴板内容丢失）；
- **Linux 原生 Wayland（`WaylandClipboardAndDnd`）**：基于 `wl_data_device_manager` 实现零死锁自持选区服务与非阻塞有界 POSIX 管道传输；
- **无头兜底（`InMemoryClipboard`）**：同样完整实现 `IRichClipboard`，可在单元测试中直接验证多格式读写。

```csharp
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

if (root.Clipboard is IRichClipboard rich)
{
    // 1. 一次写入多格式载荷（纯文本 + HTML + RTF + PNG 图片 + 自定义二进制格式）
    var payload = new MacDataObject
    {
        Text = "MacUI.Sharp V0.7-RC4",
        Html = "<b>MacUI.Sharp</b> <i>V0.7-RC4</i>",
        Rtf = @"{\rtf1\ansi {\b MacUI.Sharp} {\i V0.7-RC4}}",
        Image = MacImageSource.CreateGradientBitmap(64, 64, MacColor.FromHex("#007AFF"), MacColor.FromHex("#5856D6"))
    };
    payload.SetData("application/x-myapp-node", Encoding.UTF8.GetBytes("{\"id\":42}"));
    rich.SetDataObject(payload);

    // 2. 也可按单一格式快捷读写
    rich.SetHtml("<p>带格式的 HTML 片段</p>", plainTextFallback: "带格式的 HTML 片段");
    rich.SetFiles(new[] { @"C:\Exports\report.png" });

    // 3. 粘贴时按优先级读取富格式数据
    MacDataObject? pasted = rich.GetDataObject();
    if (pasted != null)
    {
        string? html = pasted.Html;
        string? rtf = pasted.Rtf;
        MacImageSource? image = pasted.Image;
        byte[]? customBytes = pasted.GetData<byte[]>("application/x-myapp-node");
    }
}
```

### 4.2 Win32 OLE、Linux Xdnd v5 与 Wayland 跨进程双向拖放 + 应用内拖拽

MacUI.Sharp 统一了 **外部 OS 拖入、向外部 OS 拖出** 以及 **应用内控件间拖拽**：

- **Windows（`Win32OleDragDrop`）**：零 `[ComImport]`、NativeAOT 安全的手工 COM vtable 实现，入站通过 `RegisterDragDrop` / `IDropTarget` 提供实时拖拽悬停反馈并解析 `CF_HDROP`、`CF_UNICODETEXT`、`HTML Format`（`CF_HTML`）、`Rich Text Format`（`RTF`）、`PNG` / `CF_DIB` 图像与自定义格式；出站通过 `DoDragDrop` / `IDropSource` / `IDataObject` 向资源管理器或其他桌面应用拖出多格式数据，同时向下兼容 `WM_DROPFILES`；
- **Linux X11（`X11XdndManager`）**：完整实现双向 **Xdnd v5** 协议，支持出站拖放源事件循环（跨进程递归探测 `XdndAware`/`XdndProxy` 目标、实时 `XdndPosition` / `XdndStatus` 动作反馈与 `XdndFinished` 确认），以及入站多格式（`text/uri-list`、UTF-8 文本、`text/html`、`image/png`、`text/rtf`）与 ICCCM `INCR` 大载荷分片重组；
- **Linux 原生 Wayland（`WaylandClipboardAndDnd`）**：通过 `wl_data_device_manager` 接收外部 `text/uri-list` 文件拖入事件；
- **应用内拖拽协调（`MacDragDrop` / `MacDragDropManager`）**：内置指针移动阈值触发、实时 `AllowDrop` 目标命中测试与半透明 Liquid Glass 拖拽预览胶囊。

接收拖放与发起跨进程拖拽示例：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;

// 1. 窗口级快速监听外部拖入文件
root.FilesDropped += e =>
{
    if (e.Files.Count > 0)
        MacMessage.Info($"拖入了 {e.Files.Count} 个文件：{e.Files[0]}");
};

// 2. 发起应用内或跨进程 OS 拖拽（设置 useOsDrag: true 委托给 Win32 OLE / Linux Xdnd v5）
var dragPayload = new MacDataObject
{
    Text = "https://xiaobai-lethe.github.io/MacUI.Sharp/",
    Html = "<a href=\"https://xiaobai-lethe.github.io/MacUI.Sharp/\">MacUI.Sharp 文档</a>",
    Rtf = @"{\rtf1\ansi MacUI.Sharp Docs}"
};

MacDragDropEffects effect = MacDragDrop.DoDragDrop(
    source: dragChip,
    data: dragPayload,
    allowedEffects: MacDragDropEffects.Copy,
    previewLabel: "文档链接",
    useOsDrag: true);
```

自定义控件只需设置 `AllowDrop = true` 并重写 `OnDragOver` / `OnDrop`（或简化的 `OnFilesDropped`）：

```csharp
protected override void OnDragOver(MacDragEventArgs e)
{
    if (e.Data.Files != null || e.Data.Html != null || e.Data.Rtf != null || e.Data.Image != null || e.Data.Text != null)
    {
        e.Effects = MacDragDropEffects.Copy;
        e.Handled = true;
    }
}

protected override void OnDrop(MacDragEventArgs e)
{
    if (e.Data.Files is { Count: > 0 } files)
    {
        LoadFile(files[0]);
        e.Effects = MacDragDropEffects.Copy;
        e.Handled = true;
    }
    else if (e.Data.Image != null)
    {
        ImportImage(e.Data.Image);
        e.Effects = MacDragDropEffects.Copy;
        e.Handled = true;
    }
}
```

---

## 5. 原生文件选择器、多窗口管理与关闭拦截

### 5.1 系统原生文件 / 目录选择器（`MacFileDialog`：Vista+ COM 与非阻塞 XDG Portal）

`Win32PlatformHost` 与 `LinuxPlatformHost` 启动时会自动向 `MacFileDialog` 注册各自的系统对话框实现：

- **Windows（`Win32FileDialogProvider`）**：全面采用现代 **Vista+ NativeAOT 安全手工 COM vtable** 封装的 **`IFileOpenDialog`**（支持单选、多选 `FOS_ALLOWMULTISELECT` 及 `FOS_PICKFOLDERS` 目录选择）与 **`IFileSaveDialog`**（内置 `FOS_OVERWRITEPROMPT` 覆盖确认）；当从 MTA 线程调用时自动封送至专用 STA 线程并在等待期间保活主窗口消息泵，仅在极端精简环境 COM 激活失败时才安全回退至 `comdlg32.dll`（`GetOpenFileNameW` / `GetSaveFileNameW`）与 `SHBrowseForFolderW`；
- **Linux（`LinuxFileDialogProvider`）**：在 Flatpak / Snap 沙箱或常规桌面会话中优先调用 **XDG Desktop Portal**（`org.freedesktop.portal.FileChooser`），并在原生 Wayland 下自动通过 `WaylandForeignExporter`（`zxdg_exporter_v2`）传入 `wayland:<handle>` 父窗口句柄以正确居中模态附着；等待对话框响应期间以约 16 ms 切片持续非阻塞泵送 UI 事件循环（持续响应 X11 `_NET_WM_PING` 保活与重绘，绝不触发桌面“无响应”提示），同时保留保存文件时的原生覆盖确认；无 Portal 环境下自动探测并无 shell 拼接风险地回退至 `zenity`（兼容 3.x 与 4.0+）或 `kdialog`。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;

MacFileDialogResult openResult = MacFileDialog.OpenFile(
    title: "选择要导入的图片",
    filters: new[]
    {
        new MacFileDialogFilter("图片文件", "png", "jpg", "jpeg", "gif", "webp", "svg"),
        new MacFileDialogFilter("所有文件", "*")
    });

if (openResult.Confirmed && openResult.FirstPath != null)
    MacMessage.Success($"已选择：{openResult.FirstPath}");

MacFileDialogResult saveResult = MacFileDialog.SaveFile(
    title: "导出报表",
    suggestedFileName: "summary-2026.json",
    filters: new[] { new MacFileDialogFilter("JSON 文件", "json") },
    defaultExtension: "json");

MacFileDialogResult folderResult = MacFileDialog.OpenFolder("选择工作区目录");
```

同时提供 `OpenFileAsync`、`SaveFileAsync` 与 `OpenFolderAsync` 异步包装；在单元测试中可通过 `MacFileDialog.RegisterProvider(mockProvider)` 注入模拟实现。

### 5.2 多窗口与模态子窗口（`MacWindowManager`）

通过 `MacDesktopApp.Create().Run()` 启动后，`MacWindowManager` 自动绑定当前平台宿主。打开的独立工具窗口或居中模态对话框都会自动同步 `MacConfig` 的深浅色、经典/液态玻璃风格、强调色、语言与窗口材质，在激活时自动切换 `MacUIContext`，并支持完整的最小/最大尺寸约束（`MinWidth`/`MinHeight`/`MaxWidth`/`MaxHeight`）以及 Windows（`EnableWindow`）与 Linux X11（进程内模态宿主拦截 + `_NET_WM_STATE_MODAL`）模态阻塞：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;

MacManagedWindow inspector = MacWindowManager.Open(
    new MacWindowOptions
    {
        Title = "属性检查器",
        Width = 460,
        Height = 360,
        MinWidth = 340,
        MinHeight = 260,
        MaxWidth = 720,
        MaxHeight = 680,
        BorderlessCustomChrome = true,
        Resizable = true,
        StartCentered = true
    },
    childRoot => new MacCard("独立子窗口", "与主窗口自动共享主题")
    {
        Content = new MacLabel("在任意窗口切换深浅色，这里都会即时同步。")
    }.WithMargin(18f),
    owner: mainRoot);

MacWindowManager.OpenDialog(
    title: "偏好设置",
    contentFactory: dialogRoot => BuildPreferencesView(dialogRoot),
    width: 520,
    height: 380,
    owner: mainRoot);
```

### 5.3 可取消窗口关闭拦截（`Closing`）

点击红色关闭按钮、`Alt+F4` 或代码调用 `Close()` 之前均会先触发 `Closing` 事件，将 `e.Cancel = true` 即可拦截并弹出保存确认：

```csharp
bool hasUnsavedChanges = true;

MacDesktopApp.Create()
    .UseTitle("文档编辑器")
    .OnClosing(e =>
    {
        if (!hasUnsavedChanges)
            return;

        e.Cancel = true;
        MacModal.Confirm(
            title: "有尚未保存的更改",
            message: "关闭窗口前是否放弃当前修改？",
            onConfirm: () =>
            {
                hasUnsavedChanges = false;
                MacWindowManager.ActiveWindow?.Close();
            });
    })
    .UseContent(root => BuildEditor(root))
    .Run();
```

---

## 6. 系统托盘、窗口外观集成、原生子控件嵌入与快捷键

### 6.1 跨平台高分屏系统托盘（Win32 `NOTIFYICON_VERSION_4` 与 Linux D-Bus SNI）

**`MacTrayIcon`** 统一封装了 Windows 与 Linux 系统通知区域图标、右键上下文菜单与系统通知，并在无头测试环境中自动切换至安全内存兜底：

- **Windows（`Win32TrayIcon`）**：基于 `Shell_NotifyIconW` 的 **`NOTIFYICON_VERSION_4`** 协议，使用独立隐藏顶层 `WS_POPUP` 回调窗接收 `TaskbarCreated`（资源管理器重启后自动重建托盘图标）与显示器/DPI 变更事件；自动按当前系统 DPI 渲染清晰高分屏 `HICON`，右键原生弹出菜单自动按所在显示器工作区边界裁剪（Work-Area Clamped），避免菜单越出屏幕或被任务栏遮挡；
- **Linux（`LinuxTrayIcon`）**：通过动态加载 `libdbus-1.so.3` 原生实现 Freedesktop / KDE **`org.kde.StatusNotifierItem`（SNI）** 与 **`com.canonical.dbusmenu`** 菜单协议，全面支持 KDE Plasma、GNOME AppIndicator、Waybar、XFCE、LXQt 等现代 Wayland 与 X11 桌面环境，内置 24/48px 高分屏 ARGB 图标编码；在未运行 `StatusNotifierWatcher` 的经典 X11 环境中自动平滑回退至 `_NET_SYSTEM_TRAY_S{n}` XEmbed 托盘，通知自动转发至 `notify-send`。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;

// 传入主窗口句柄（也可无参构造）
var tray = new MacTrayIcon(root.AttachedWindow?.NativeHandle ?? default)
{
    Tooltip = "MacUI.Sharp Studio"
};

tray.AddMenuItem("显示主窗口", () =>
    {
        if (root.AttachedWindow is IAdvancedWindowCapability adv)
        {
            adv.Restore();
            adv.Activate();
        }
    })
    .AddMenuItem("切换深色模式", () => MacConfig.ToggleDarkMode())
    .AddSeparator()
    .AddMenuItem("退出应用", () => MacWindowManager.CloseAll());

tray.DoubleClicked += () =>
{
    if (root.AttachedWindow is IAdvancedWindowCapability adv)
        adv.Activate();
};

tray.Show();
tray.ShowNotification("后台同步完成", "所有工作区配置已保存。");

// 窗口关闭时释放托盘图标资源
root.AttachedWindow!.Closed += () => tray.Dispose();
```

> 若在 Windows 上需要为 `Win32TrayIcon` 单独加载自定义 `.ico` / `.png` 图标，可调用 `Win32TrayIcon.SetIcon(MacImageSource)` 或 `Win32TrayIcon.SetIconFromFile(path)`（同样支持按系统 DPI 动态重采样刷新）。

### 6.2 窗口图标、任务栏进度、系统材质与主题跟随（含高对比度 / DWM 强调色与 KDE `kdeglobals`）

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Primitives;

MacImageSource appIcon = MacImageSource.FromFile("assets/icon.png");

MacDesktopApp.Create()
    .UseTitle("MacUI.Sharp Studio")
    .UseIcon(appIcon)                           // Windows HICON / Linux EWMH _NET_WM_ICON
    .UseBackdrop(MacWindowBackdropType.Mica)    // Windows 11 Mica / MicaAlt / Acrylic / Tabbed，Linux KDE Blur
    .FollowSystemTheme(true)                    // 自动跟随系统浅色 / 深色外观
    .UseContent(root => BuildMainView(root))
    .Run();
```

运行时可随时调用 `root.SetWindowIcon(icon)`、`root.SetBackdrop(...)`、`root.SetTaskbarProgress(state, progress)`（Windows 通过 `ITaskbarList3` 显示 `Normal` / `Indeterminate` / `Paused` / `Error` / `None` 任务栏进度）以及 `MacWindowManager.SetTaskbarOverlayIcon(root, badgeIcon, description)`。

开启 `MacConfig.FollowSystemTheme = true` 后的平台监听机制：
- **Windows（`Win32SystemThemeProvider`）**：监听注册表 `HKCU\...\Personalize\AppsUseLightTheme`（`RegNotifyChangeKeyValue`），并内置 **`DetectHighContrastEnabled()`**（`SPI_GETHIGHCONTRAST` 无障碍高对比度检测）与 **`QuerySystemAccentColor()`**（`DwmGetColorizationColor` DWM 强调色查询）；
- **Linux（`LinuxSystemThemeProvider`）**：通过进程级引用计数单监听器和 `dbus-monitor` 订阅 XDG Desktop Portal **`org.freedesktop.portal.Settings::SettingChanged`** 实时推送信号，按序综合探测 XDG Portal `color-scheme`、GNOME `gsettings`、**KDE Plasma `kdeglobals`**（解析 `[Colors:Window]` Rec.709 亮度与 `[General] ColorScheme`）以及 `GTK_THEME`，并在无 D-Bus 推送环境下以 2.5 秒间隔无缝兜底轮询。

### 6.3 原生子控件嵌入（`MacNativeControlHost`：WebView2 / LibVLC）

```csharp
using MacUI.Sharp.Controls;

var webViewSlot = new MacNativeControlHost(placeholderText: "正在加载内嵌浏览器...")
{
    Height = 420f,
    CornerRadius = 12f
};
// 拿到原生子窗口句柄（Windows HWND 或 Linux X11 Window）后挂载：
// webViewSlot.Attach(nativeChildHwnd);
```

- **Windows**：通过 `Win32NativeChildHost` 自动设置 `WS_CHILD | WS_CLIPSIBLINGS` 并调用 `SetParent` + `SetWindowPos`；
- **Linux X11**：通过 `X11NativeChildHost` 调用 `XReparentWindow`、`XMoveResizeWindow` 与 `XMapWindow` / `XUnmapWindow`；
- 布局变化、窗口缩放或 DPI 切换时自动按 `DpiScale` 换算物理像素边界并同步显隐，未挂载或无头测试时自动绘制圆角占位卡片。

### 6.4 窗口快捷键管理（`MacHotkeyManager`）

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;

MacDesktopApp.Create()
    .UseTitle("快捷键示例")
    .UseHotkey(MacKey.D, MacKeyModifiers.Control | MacKeyModifiers.Shift, () => MacConfig.ToggleDarkMode(), id: "toggle-dark")
    .UseHotkey(MacKey.G, MacKeyModifiers.Control | MacKeyModifiers.Shift, () => MacConfig.ToggleLiquidGlass(), id: "toggle-glass")
    .UseContent(root =>
    {
        IDisposable tempHotkey = root.Hotkeys.Register(
            MacKey.S,
            MacKeyModifiers.Control,
            () => MacMessage.Success("已保存文档（Ctrl+S）"),
            id: "save-doc");

        return BuildPage(root, tempHotkey);
    })
    .Run();
```

---

## 7. Linux 原生 Wayland、X11 深度交互与无头合成器冒烟

### 7.1 X11 与原生 Wayland 双后端能力全景对比

在 Linux 桌面上，`MacUI.Sharp.Linux` 提供生产级的 **X11** 与 **原生 Wayland** 双后端实现（均零 GTK / Qt / SDL 依赖，完全适配 `.NET 8–11` NativeAOT 与 `.NET Framework 4.8` 编译）：

| 维度 | Linux X11 后端（默认） | Linux 原生 Wayland 后端（`PreferWayland` / `--wayland`） |
| :--- | :--- | :--- |
| **适用会话** | X11 桌面与 XWayland | GNOME / KDE Plasma / Sway / Weston / wlroots 原生 Wayland 会话 |
| **渲染API选择** | 现代 GLX (`glXChooseFBConfig` / `glXCreateContextAttribsARB`) / EGL（均含上下文丢失自愈恢复）/ `XPutImage` 软件兜底 | `WaylandEgl`（`wl_surface::frame` + `eglSwapInterval(0)`）→ `WaylandShm`（双缓冲预乘 ARGB8888）→ `Software` |
| **核心窗口协议** | Xlib + EWMH（含 `_NET_WM_PING` 保活、`PMaxSize`、`_NET_WM_STATE_DEMANDS_ATTENTION`）+ Motif | `wl_compositor`、`wl_surface`、`xdg_wm_base` / `xdg_toplevel`、`wl_seat`（`wl_pointer` v8/v9 / `wl_keyboard`） |
| **多屏与 HiDPI** | `X11ScreenProvider`（XRandR 1.5 逐屏刷新率与 `ScreensChanged` 热插拔） | `WaylandScreenProvider` + `wl_output` v4 + `wp_fractional_scale_manager_v1` + `wp_viewporter` 分数倍 HiDPI 缩放 |
| **浮层弹窗与输入法** | `X11OsPopupWindow`（指针捕获 + `XShape` + 高分屏主题光标）；`setlocale(LC_CTYPE, "")` + 顶层 `XFilterEvent` + 固定参数安全 XIM | `WaylandOsPopupWindow`（`xdg_popup` + `xdg_positioner` + `wl_shm`）；`WaylandTextInputManager`（`zwp_text_input_v3` 双缓冲 `done` 原子提交） |
| **输入、剪贴板与拖放** | XInput2 2.2+ `X11SmoothScrollTracker` 精确触控板滚动；`libXcursor.so.1` 光标；Group-0 非拉丁快捷键；完整 ICCCM `X11Clipboard`（含 `PRIMARY` / `INCR` > 256 KB / `SAVE_TARGETS`）与双向 Xdnd v5 | `wl_pointer` v8 `axis_value120` 高精度平滑滚轮；`wp_cursor_shape_manager_v1` 光标；XKB 键映射、死键组合与定时器按键重复；`wl_data_device_manager` 剪贴板与 `text/uri-list` 拖入 |
| **桌面服务集成** | D-Bus `org.kde.StatusNotifierItem`（SNI）+ `dbusmenu` 托盘（XEmbed 回退）、非阻塞 XDG Portal 文件框、D-Bus `SettingChanged` + KDE `kdeglobals` 实时主题监听、AT-SPI2 | 同左，并额外通过 `WaylandForeignExporter`（`zxdg_exporter_v2`）导出 `wayland:<handle>` 让 XDG Portal 文件框正确模态附着父窗 |

### 7.2 启用原生 Wayland（`--wayland` / `PreferWayland`）与核心协议栈

在代码中通过 `.PreferWayland(true)` 启用原生 Wayland；运行官方 Studio Demo 时可直接附加 **`--wayland`** 命令行参数：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;

MacDesktopApp.Create()
    .UseTitle("Linux 原生 Wayland 示例")
    .PreferWayland(true)
    .UseContent(root => new MacLabel("当前渲染后端：" + root.ActiveBackendLabel))
    .Run();
```

```bash
# 使用 --wayland 参数直接体验官方 Studio Demo 原生 Wayland 会话
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --wayland
```

启动时 `LinuxPlatformHost` 会自动检查 `WAYLAND_DISPLAY` 并探测 `libwayland-client.so.0`；若当前环境不是 Wayland 会话或缺少客户端库，会自动无缝回退至 X11 宿主，不会报错退出。

Series 0.7 原生 Wayland 协议栈关键能力：
- **合成器驱动帧同步**：通过 `wl_surface::frame` / `wl_callback` 与 `eglSwapInterval(0)` 按合成器真实刷新节拍提交帧，避免阻塞式 `eglSwapBuffers` 导致多窗口消息循环饥饿；
- **分数倍缩放与 `WaylandScreenProvider`**：同时绑定 `wp_fractional_scale_manager_v1` 与 `wp_viewporter`，直接以 125%、150%、175% 等非整数倍率向 Skia 渲染API 输出像素级清晰表面，并通过 `WaylandScreenProvider` 将 `wl_output` v4 物理模式与 `wl_surface::enter` 关联暴露给 `MacScreen`；
- **原生浮层 `xdg_popup`**：`WaylandOsPopupWindow` 通过 `xdg_positioner` 声明锚点、重力与防溢出规则，让右键菜单、下拉列表与 Tooltip 突破父窗边界；
- **原生输入法 `zwp_text_input_v3`**：`WaylandTextInputManager` 严格遵循协议双缓冲语义，在 `done` 事件到来时原子提交预编辑与文本，并精准执行 UTF-8 字节偏移与 C# UTF-16 字符索引双向换算（正确处理中文与四字节 Emoji 代理对）；
- **XDG Portal 父窗导出 `zxdg_exporter_v2`**：`WaylandForeignExporter` 自动为顶层 `wl_surface` 导出 `zxdg_exported_v2` 句柄并注册 `wayland:<handle>`，使 `MacFileDialog` 调用 XDG Desktop Portal 时能够正确模态附着到当前应用窗口之上。

### 7.3 Linux X11 高精度输入、桌面集成与自愈图形

Series 0.7 对 Linux X11 后端进行了全链路深度打磨（详见[Win32 & Linux 平台后端解析](../development/platform-backends.md)）：
- **XInput2 2.2+ 精确触控板平滑滚动（`X11SmoothScrollTracker`）**：自动查询 `XIScrollClass` 评估器，过滤焦点切换与设备断开毛刺，输出与按钮 4/5/6/7 符号一致的像素级平滑滚动增量；
- **高分屏光标与非拉丁键盘布局快捷键**：`X11CursorThemeHelper` 通过 `libXcursor.so.1` 加载匹配缩放比的系统主题光标；`X11KeyboardLayoutHelper` 在西里尔语、希腊语或中文等非拉丁键盘布局下自动回退解析 Group-0 拉丁键位，确保 `Ctrl+C` / `Ctrl+V` / `Ctrl+Z` 始终可用；
- **固定参数安全 XIM 与 `_NET_WM_PING`**：初始化即调用 `setlocale(LC_CTYPE, "")` 并在事件循环顶层接入 `XFilterEvent`，以固定参数签名消除跨架构变参 ABI 风险；原生回复 `_NET_WM_PING` 心跳避免窗口管理器误报无响应；
- **现代 GLX 与自愈图形恢复**：`X11GlxEglPresenter` 升级为 `glXChooseFBConfig` + `glXCreateContextAttribsARB`，发生图形上下文丢失或驱动重置时自动清理并重建 Skia 渲染API 表面，不可恢复时无缝降级至软件光栅化。

### 7.4 无头 Xvfb 与 Weston 实机窗口冒烟验证（`--live-smoke-ms`）

在无显示器的 Linux CI 环境或开发容器中，官方 Demo 提供 **`--live-smoke-ms <ms>`** 参数用于执行**真实窗口生命周期与 Skia 渲染API 实机冒烟测试**：程序会拉起完整的原生 X11 或原生 Wayland 窗口、运行消息循环与渲染帧指定毫秒数、打印包含 **`LIVE_SMOKE_OK`** 与实际激活后端名称的诊断行，然后优雅关闭并退出（返回码 `0`）。

安装依赖（Debian / Ubuntu）：

```bash
sudo apt-get update
sudo apt-get install -y --no-install-recommends xvfb xauth weston
```

#### 1) 在 `xvfb-run` 下验证真实 X11 窗口

```bash
unset WAYLAND_DISPLAY
xvfb-run -a -s "-screen 0 1280x800x24" \
  dotnet run --project samples/MacUI.Sharp.Demo -c Release -f net10.0 --no-build -- \
  --live-smoke-ms 600
```

成功时控制台会输出包含 `LIVE_SMOKE_OK` 的校验日志。

#### 2) 在无头 `weston` 合成器下验证真实原生 Wayland 窗口

```bash
runtime_dir="$(mktemp -d "${TMPDIR:-/tmp}/macui-wayland-smoke.XXXXXX")"
chmod 700 "$runtime_dir"
export XDG_RUNTIME_DIR="$runtime_dir"
export WAYLAND_DISPLAY="wayland-ci"
unset DISPLAY

# 启动无头 Weston 合成器
weston --backend=headless-backend.so --socket=wayland-ci --width=1280 --height=800 --idle-time=0 \
  >"$runtime_dir/weston.log" 2>&1 &
WESTON_PID=$!

# 等待 Wayland Socket 就绪后运行原生 Wayland 实机窗口冒烟
for _ in $(seq 1 50); do [ -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ] && break; sleep 0.1; done
dotnet run --project samples/MacUI.Sharp.Demo -c Release -f net10.0 --no-build -- \
  --wayland --live-smoke-ms 600

kill "$WESTON_PID" 2>/dev/null || true
wait "$WESTON_PID" 2>/dev/null || true
rm -rf "$runtime_dir"
```

成功时输出中的 `LIVE_SMOKE_OK` 行将明确标识已通过原生 `Wayland` 后端完成真实窗口呈现与优雅退出（与 `.github/workflows/ci.yml` 中的双合成器门禁完全一致）。

---

## 8. 图形渲染API升级、局部重绘与无障碍访问

### 8.1 脏矩形局部重绘（`MacDirtyRectTracker`）与自愈 GPU 回退

`MacWindowRoot` 默认启用 **`EnablePartialRepaint = true`**：
- 控件悬停、开关滑动、光标闪烁等局部刷新会通过 `InvalidateVisual(dirtyBounds)` 上报脏区；
- `MacDirtyRectTracker` 将同帧脏区合并并向外安全扩张 4 DIP 抗锯齿余量后通过 `canvas.ClipRect(...)` 裁剪光栅化范围；
- 发生窗口缩放、重新布局、打开浮层、启用半透明系统材质或脏区面积超过阈值时自动回退全屏重绘，确保画面无残影；
- **全平台自愈式 GPU 图形恢复**：Windows 上实时监测 ANGLE `EGL_CONTEXT_LOST` / DXGI 设备重置与 WGL `glGetGraphicsResetStatusARB`，Linux 上监测现代 GLX / EGL 上下文失效，自动重建 `GRContext` 与渲染表面，并在硬件不可用时平滑回退至 Software DIB / `XPutImage` / `WaylandShm`，杜绝黑屏与崩溃。

### 8.2 HarfBuzz / BiDi 排版、高精度输入法、流式动图与多图层彩色 SVG

- **HarfBuzz 塑形与双向文本（`SkiaHarfBuzzTextShaper`）**：支持 Unicode BiDi（阿拉伯语 / 希伯来语）、印度语系/泰语组合字符、原子化 Emoji ZWJ 复合表情与编程连字，内置线程安全 LRU 缓存并在极简环境优雅回退 `SKFont`；
- **精细触控板滚轮与增强 CJK 输入法**：Windows 支持高精度触控板 sub-120 滚轮缩放与 `SPI_GETWHEELSCROLLLINES` 联动，完整解析 `GCS_COMPATTR` / `GCS_COMPCLAUSE` 组合下划线、`IMR_QUERYCHARPOSITION` 与 `ImmSetCompositionFontW`；Linux 端分别通过 XInput2 / 安全 XIM 与 Wayland `axis_value120` / `zwp_text_input_v3` 提供同等体验；
- **O(1) 流式动图与多图层彩色 SVG**：`MacImage` 直接播放 GIF、动态 WebP 与流式 APNG，支持 `PlayAnimation` 暂停/继续与 `ResetAnimation()`；`MacSvgDocument` 支持 `<svg viewBox>`、`<defs>`、线性/径向渐变、`<clipPath>`、分组变换与基础矢量图元，可通过 `MacSvgIcon.FromSvgXml(...)` 或 `MacSvgIcon.FromSvgFile(...)` 直接加载。

### 8.3 无障碍访问（Windows UIA / Linux AT-SPI2）

- **`MacAccessibilityTreeBuilder`**：自动收集视觉树的角色（`MacAccessibilityRole`）、名称、值、勾选态、边界与焦点状态，并通过 `IMacAccessibilityActionProvider` 支持读屏与自动化工具触发聚焦、点击、切换与滑块赋值；
- **Windows（`Win32AccessibilityProvider`）**：接入 Windows UI Automation（Narrator / NVDA / Inspect），零 `[ComImport]` 适配 NativeAOT；
- **Linux（`LinuxAccessibilityBridge`）**：映射为 AT-SPI2 角色与状态，配合 Orca 读屏使用。

任意控件均可通过 `AccessibilityName` 与 `AccessibilityHelpText` 自定义无障碍读屏文案。

---

## 9. 零样板 MVVM 绑定与异步校验

直接继承 **`MacBindableObject`** 即可省略重复的 `INotifyPropertyChanged` 样板代码，配合单向/双向绑定扩展与集中释放容器 **`MacBindingScope`**：

```csharp
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;

public sealed class ProfileViewModel : MacBindableObject
{
    private string _userName = "Alex";
    private bool _notificationsEnabled = true;

    public string UserName
    {
        get => _userName;
        set
        {
            if (SetProperty(ref _userName, value))
                OnPropertyChanged(nameof(Greeting));
        }
    }

    public bool NotificationsEnabled
    {
        get => _notificationsEnabled;
        set => SetProperty(ref _notificationsEnabled, value);
    }

    public string Greeting => $"你好，{UserName}！";
}
```

配合 `MacBindingScope` 在页面卸载时一键释放全部订阅：

```csharp
using var scope = new MacBindingScope();
var vm = new ProfileViewModel();

var greetingLabel = new MacLabel();
scope.Add(greetingLabel.BindText(vm, nameof(ProfileViewModel.Greeting), m => m.Greeting));

var nameField = new MacTextField("输入昵称...");
scope.Add(nameField.BindText(
    vm,
    nameof(ProfileViewModel.UserName),
    m => m.UserName,
    (m, text) => m.UserName = text));

var notifySwitch = new MacSwitch(false, "开启桌面提醒");
scope.Add(notifySwitch.BindIsOn(
    vm,
    nameof(ProfileViewModel.NotificationsEnabled),
    m => m.NotificationsEnabled,
    (m, on) => m.NotificationsEnabled = on));
```

同时内置全交互控件 `ICommand` 绑定、防重入异步命令 **`MacAsyncRelayCommand`**、`INotifyDataErrorInfo` 实时错误同步（`MacDataErrorInfoBinder`）以及声明式同步/异步校验容器 **`MacForm`** / **`MacFormField`**（详见[125+ 控件参考指南 §7.3](./controls-guide.md#_7-文本与富表单输入)）。

---

## 10. 官方项目脚手架模板与 NativeAOT 选项

官方独立模板 NuGet 包 **`MacUI.Sharp.Templates`**（当前版本 **`0.7.0-rc.4`**）内置两套开箱即用的 C# 桌面项目模板，在 `V0.7-RC4` 中均已同步升级为：
- 单包引用 **`MacUI.Sharp.Desktop`（`0.7.0-rc.4`）** 与零反射 **`MacDesktopApp.Create()`** 启动入口；
- Windows 默认 `<OutputType>WinExe</OutputType>` 无控制台黑框，自动包含 Per-Monitor V2 高分屏 `app.manifest`、`.NET Framework 4.8` `App.config` 与 ClearType 清晰文字；
- 内置 **`--aot`** 参数开关，可在 `.NET 8–11` 项目中一键生成 NativeAOT 就绪工程配置。

| 模板短名称 | 适用场景 | 内置示例内容 |
| :--- | :--- | :--- |
| **`macui-app`** | 标准桌面应用起步 | 侧边栏导航、Classic/Liquid Glass 主题与深浅色切换、消息提示、通知与弹窗 |
| **`macui-mvvm`** | MVVM 多窗口工作台 | `MacBindableObject`、`MacObservableProperty`、`MacRelayCommand`、`MacFileDialog` 与 `MacWindowManager` |

### 安装模板并新建项目

```bash
# 1. 安装官方模板包（V0.7-RC4）
dotnet new install MacUI.Sharp.Templates::0.7.0-rc.4

# 2. 创建标准桌面应用（默认 net10.0、简体中文，内置 MacUI.Sharp.Desktop）
dotnet new macui-app -n MyMacApp

# 3. 创建启用 NativeAOT 配置的标准应用（--aot 适用于 net8.0 / net9.0 / net10.0 / net11.0）
dotnet new macui-app -n MyAotApp -f net10.0 --aot

# 4. 创建 MVVM 多窗口项目，并按需指定目标框架、初始语言与 --aot
dotnet new macui-mvvm -n MyStudioApp -f net10.0 --lang zh-CN --aot

# 支持的目标框架：net48 | net8.0 | net9.0 | net10.0 | net11.0
# 支持的初始语言：zh-CN | en-US

# 5. 运行或原生发布
cd MyAotApp
dotnet run
dotnet publish -c Release -r win-x64   # Linux 请替换为 -r linux-x64
```

如需卸载模板包：

```bash
dotnet new uninstall MacUI.Sharp.Templates
```
