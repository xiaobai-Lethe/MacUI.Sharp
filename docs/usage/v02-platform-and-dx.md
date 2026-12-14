# 桌面平台能力、NativeAOT 与项目脚手架

本文全面介绍 **MacUI.Sharp（V0.5-RC4 / `0.5.0-rc.4`）** 面向 **Windows（Win32）** 与 **Linux（X11 + 原生 Wayland）** 的桌面原生能力、一键安装聚合包与 NativeAOT / 裁剪部署链路、多屏与 OS 顶层浮层窗口、富格式剪贴板与双向拖放、图形渲染API升级、无障碍访问、轻量 MVVM 绑定以及官方 `dotnet new` 项目脚手架模板（含 `--aot` 选项）。

> 所有核心 API 均同时兼容 **`.NET Framework 4.8`** 与 **`.NET 8 / 9 / 10 / 11`**，并可在无头自动化测试环境中安全运行；NativeAOT 与 IL 裁剪支持适用于 **`.NET 8–11`**。

---

## 目录

1. [一键桌面包与 NativeAOT / 裁剪部署](#_1-一键桌面包与-nativeaot-裁剪部署)
2. [多显示器发现与高级窗口控制](#_2-多显示器发现与高级窗口控制)
3. [OS 顶层浮层弹窗窗口](#_3-os-顶层浮层弹窗窗口)
4. [富格式剪贴板与双向拖放](#_4-富格式剪贴板与双向拖放)
5. [原生文件选择器、多窗口管理与关闭拦截](#_5-原生文件选择器、多窗口管理与关闭拦截)
6. [窗口外观集成、原生子控件嵌入与快捷键](#_6-窗口外观集成、原生子控件嵌入与快捷键)
7. [Linux 原生 Wayland 与 X11 双后端](#_7-linux-原生-wayland-与-x11-双后端)
8. [图形渲染API升级、局部重绘与无障碍访问](#_8-图形渲染api升级、局部重绘与无障碍访问)
9. [零样板 MVVM 绑定与异步校验](#_9-零样板-mvvm-绑定与异步校验)
10. [官方项目脚手架模板与 NativeAOT 选项](#_10-官方项目脚手架模板与-nativeaot-选项)

---

## 1. 一键桌面包与 NativeAOT / 裁剪部署

### 1.1 `MacUI.Sharp.Desktop` 一键安装与 `MacDesktopApp.Create()`

自 `V0.5` 起，桌面应用不再需要分别手动安装 4 个底层 NuGet 包。只需安装聚合包 **`MacUI.Sharp.Desktop`**，即可一次性引入 `MacUI.Sharp` 核心框架、`MacUI.Sharp.Skia` 渲染API以及 `MacUI.Sharp.Win32` / `MacUI.Sharp.Linux` 原生平台后端：

```bash
dotnet add package MacUI.Sharp.Desktop --version 0.5.0-rc.4
```

应用入口推荐使用 **`MacDesktopApp.Create()`**（或在现有 `MacAppBuilder` 上链式调用 `.UseDesktopPlatform()`）：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Theme;

MacDesktopApp.Create()
    .UseTitle("MacUI.Sharp Studio", "V0.5-RC4 · Windows & Linux")
    .UseSize(1080, 700, minWidth: 720, minHeight: 480)
    .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
    .UseContent(root => new MacLabel($"当前渲染后端：{root.ActiveBackendLabel}"))
    .Run();
```

底层机制：
- **零反射平台引导**：`MacDesktopApp` 通过 `MacPlatformRegistry` 与 `.NET 8+` `[ModuleInitializer]` 静态注册当前操作系统的平台宿主工厂，完全不依赖运行时反射探测程序集；
- **对端后端自动裁除**：在 `.NET 8–11` 上通过直接判断 `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()`，ILLink 与 NativeAOT 在发布 `win-x64` 时会自动裁剪掉 Linux 后端代码，发布 `linux-x64` 时自动裁剪掉 Win32 后端代码；
- **`.NET Framework 4.8` 同步兼容**：在 `net48` 上同样直接调用 `MacDesktopApp.Create()` 即可按运行平台绑定宿主。

### 1.2 NativeAOT (`PublishAot`) 与 IL 裁剪 (`PublishTrimmed`)

`V0.5-RC4` 全仓核心库与桌面平台后端均标记 `IsTrimmable=true`、`IsAotCompatible=true`，Win32 互操作（含 OLE 拖放、文件对话框、任务栏进度、UIA）与 Linux 互操作（X11 / 原生 Wayland）均消除 `[ComImport]` 与动态反射，并已在 Windows 与 Linux 双平台 CI 中接入真实 `PublishAot=true` 和 `PublishTrimmed=true` 发布冒烟门禁。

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
    <PackageReference Include="MacUI.Sharp.Desktop" Version="0.5.0-rc.4" />
  </ItemGroup>
</Project>
```

发布原生可执行文件：

```bash
# Windows x64 NativeAOT 发布（需已安装 Visual Studio C++ 桌面构建工具）
dotnet publish -c Release -r win-x64

# Linux x64 NativeAOT 发布（需已安装 clang / zlib 开发包）
dotnet publish -c Release -r linux-x64

# 若仅需裁剪发布而非 NativeAOT，可将 <PublishAot> 替换为：
# dotnet publish -c Release -r win-x64 --self-contained true -p:PublishTrimmed=true
```

---

## 2. 多显示器发现与高级窗口控制

### 2.1 多显示器查询（`MacScreen` 与 `MacScreenInfo`）

`Win32PlatformHost`（`Win32ScreenProvider`）与 `LinuxPlatformHost`（`X11ScreenProvider`）启动时会自动向 **`MacScreen`** 注册原生多屏提供程序，可实时枚举所有物理显示器及其工作区、DPI 缩放与刷新率；在无头测试环境中自动返回 `1920×1080 @ 60Hz` 安全兜底描述。

```csharp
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

桌面原生窗口（Win32、`X11Window` 与 `WaylandWindow`）实现了 **`IAdvancedWindowCapability`**，支持窗口几何定位、无边框真全屏、置顶、任务栏显隐、透明度、鼠标点击穿透以及最小化/最大化按钮约束：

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

---

## 3. OS 顶层浮层弹窗窗口

传统自绘框架中的右键菜单、下拉列表与 Tooltip 一旦超出主窗口客户区就会被生硬裁切。MacUI.Sharp 通过 **`IOsPopupWindow`** 与 **`IOsPopupHostCapability`** 打通了跨窗体 OS 顶层浮层窗口：

- **Windows（`Win32OsPopupWindow`）**：基于 `WS_POPUP | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED` 分层无边框窗口，使用 Skia 预乘 Alpha BGRA 位图通过 `UpdateLayeredWindow`（`ULW_ALPHA`）合成，支持真正超出主窗边界的圆角毛玻璃与柔和投影，且不抢夺主窗焦点；
- **Linux X11（`X11OsPopupWindow`）**：基于 32-bit ARGB `override_redirect` 顶层浮层窗口，软件光栅化预乘 BGRA 并自动抑制次像素彩边，完整路由指针与滚轮输入；
- **自动溢出升级与显式开启**：当非模态浮层超出主窗口边界时，`MacPopupLayer` 会自动将其托管到 OS 顶层浮层窗口；也可通过 `MacPopupOptions` 显式指定始终使用 OS 顶层浮层：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;

var popupCard = new MacCard("独立 OS 浮层", "可自然延伸至主窗口边界之外")
{
    Content = new MacLabel("支持透明圆角、柔光阴影与 Esc / 外部点击关闭。")
}.WithSize(280f, 120f);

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

### 4.1 富格式剪贴板（`IRichClipboard` 与 `MacDataObject`）

`IRichClipboard` 继承自 `IMacClipboard`，在保持纯文本完全向后兼容的基础上，原生支持 **HTML 片段、图片（`MacImageSource`）、文件列表与自定义格式**：
- **Windows（`Win32Clipboard`）**：读写 `CF_UNICODETEXT`、`HTML Format`（CF_HTML）、`Rich Text Format`、`PNG` + `CF_DIB`/`CF_DIBV5` 与 `CF_HDROP`，内置瞬态剪贴板锁重试机制；
- **Linux X11（`X11Clipboard`）**：基于 ICCCM `CLIPBOARD` 选区所有权与 `TARGETS` 协商，支持 `text/plain`、`text/html`、`image/png`、`text/uri-list` / `x-special/gnome-copied-files`，并支持大载荷 ICCCM `INCR` 分片传输；
- **无头兜底（`InMemoryClipboard`）**：同样实现 `IRichClipboard`，可在单元测试中直接验证富媒体剪贴板读写。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

if (root.Clipboard is IRichClipboard rich)
{
    // 1. 写入 HTML（附带纯文本回退）
    rich.SetHtml("<b>MacUI.Sharp</b> <i>V0.5-RC4</i>", plainTextFallback: "MacUI.Sharp V0.5-RC4");

    // 2. 写入或读取位图与文件列表
    if (rich.ContainsImage())
    {
        MacImageSource? pastedImg = rich.GetImage();
    }

    rich.SetFiles(new[] { @"C:\Exports\report.png" });
}
```

### 4.2 Win32 OLE 与 Linux Xdnd 跨进程双向拖放 + 应用内拖拽

MacUI.Sharp 统一了 **外部 OS 拖入、向外部 OS 拖出** 以及 **应用内控件间拖拽**：
- **Windows（`Win32OleDragDrop`）**：零 `[ComImport]`、NativeAOT 安全的手工 COM vtable 实现，入站通过 `RegisterDragDrop` / `IDropTarget` 提供实时拖拽悬停反馈，出站通过 `DoDragDrop` / `IDropSource` / `IDataObject` 向资源管理器或其他桌面应用拖出文本、HTML 与文件，同时向下兼容 `WM_DROPFILES`；
- **Linux X11（Xdnd）**：实现 X11 `Xdnd` 协议双向拖放，实时协商 `XdndPosition` / `XdndStatus` / `XdndDrop` 并解码 RFC 8089 `text/uri-list`；
- **应用内拖拽协调（`MacDragDrop` / `MacDragDropManager`）**：内置指针移动阈值触发、实时 `AllowDrop` 目标命中测试与半透明 Liquid Glass 拖拽预览胶囊。

接收拖放（兼容外部文件与任意 `MacDataObject`）：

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

// 2. 发起应用内或跨进程 OS 拖拽（设置 useOsDrag: true 委托给 Win32 OLE / X11 Xdnd）
MacDataObject payload = MacDataObject.FromText("https://xiaobai-lethe.github.io/MacUI.Sharp/");
MacDragDropEffects effect = MacDragDrop.DoDragDrop(
    source: dragChip,
    data: payload,
    allowedEffects: MacDragDropEffects.Copy,
    previewLabel: "文档链接",
    useOsDrag: true);
```

自定义控件只需设置 `AllowDrop = true` 并重写 `OnDragOver` / `OnDrop`（或简化的 `OnFilesDropped`）：

```csharp
protected override void OnDragOver(MacDragEventArgs e)
{
    if (e.Data.Files != null || e.Data.Text != null)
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
}
```

---

## 5. 原生文件选择器、多窗口管理与关闭拦截

### 5.1 系统原生文件 / 目录选择器（`MacFileDialog`）

`Win32PlatformHost` 与 `LinuxPlatformHost` 启动时会自动向 `MacFileDialog` 注册各自的系统对话框实现：
- **Windows**：文件选择调用 `comdlg32.dll`（`GetOpenFileNameW` / `GetSaveFileNameW`），目录选择采用现代 Vista+ COM `IFileOpenDialog`（`FOS_PICKFOLDERS`），并在 MTA 线程调用时自动封送至专用 STA 线程防死锁；
- **Linux**：优先接入现代桌面的 **XDG Desktop Portal** 原生文件选择器，在无 Portal 环境下自动探测并回退至 `zenity` 或 `kdialog`（无 shell 拼接风险）。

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

通过 `MacDesktopApp.Create().Run()` 启动后，`MacWindowManager` 自动绑定当前平台宿主。打开的独立工具窗口或居中模态对话框都会自动同步 `MacConfig` 的深浅色、经典/液态玻璃风格、强调色、语言与窗口材质，并在激活时自动切换 `MacUIContext`：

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

## 6. 窗口外观集成、原生子控件嵌入与快捷键

### 6.1 窗口图标、任务栏进度、系统材质与主题跟随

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

运行时可随时调用 `root.SetWindowIcon(icon)`、`root.SetBackdrop(...)` 与 `root.SetTaskbarProgress(state, progress)`（Windows 通过 `ITaskbarList3` 显示 `Normal` / `Indeterminate` / `Paused` / `Error` / `None` 任务栏进度）。开启 `MacConfig.FollowSystemTheme = true` 后，Windows 监听注册表 `AppsUseLightTheme`，Linux 监听 XDG Desktop Portal / `gsettings` / `GTK_THEME`。

### 6.2 原生子控件嵌入（`MacNativeControlHost`：WebView2 / LibVLC）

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

### 6.3 窗口快捷键管理（`MacHotkeyManager`）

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

## 7. Linux 原生 Wayland 与 X11 双后端

在 Linux 桌面上，`MacUI.Sharp.Linux` 提供完整的 **X11** 与 **原生 Wayland** 双后端实现：

| 维度 | X11 后端（默认） | 原生 Wayland 后端（可选开启） |
| :--- | :--- | :--- |
| **适用会话** | X11 桌面与 XWayland | GNOME / KDE Plasma / wlroots 原生 Wayland 会话 |
| **渲染API选择** | GLX / EGL / 软件光栅化安全降级 | `WaylandEgl` → `WaylandShm`（双缓冲 ARGB8888）→ `Software` |
| **核心窗口协议** | Xlib + EWMH + RandR + ICCCM + Xdnd | `wl_compositor`、`wl_surface`、`xdg_wm_base` / `xdg_toplevel`、`wl_seat`（`wl_pointer` / `wl_keyboard`） |
| **高级特性** | `X11OsPopupWindow`、`X11Clipboard`（含 `INCR`）、`X11NativeChildHost`、Xdnd 双向拖放、XEmbed/SNI 托盘 | `IAdvancedWindowCapability`、`IPerformanceWindowCapability`、高分屏缩放、透明圆角、关闭拦截、系统主题监听与 AT-SPI2 |

通过 `PreferWayland(true)` 在代码中启用原生 Wayland（官方 Studio Demo 也提供 `--wayland` 命令行参数直接体验）：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;

MacDesktopApp.Create()
    .UseTitle("Linux Wayland 示例")
    .PreferWayland(true)
    .UseContent(root => new MacLabel("当前渲染后端：" + root.ActiveBackendLabel))
    .Run();
```

启动时自动检查 `WAYLAND_DISPLAY` 并探测 `libwayland-client.so.0`；若当前环境不是 Wayland 会话或缺少运行库，会自动无缝回退至 X11 宿主，不会报错退出。

---

## 8. 图形渲染API升级、局部重绘与无障碍访问

### 8.1 脏矩形局部重绘（`MacDirtyRectTracker`）

`MacWindowRoot` 默认启用 **`EnablePartialRepaint = true`**：
- 控件悬停、开关滑动、光标闪烁等局部刷新会通过 `InvalidateVisual(dirtyBounds)` 上报脏区；
- `MacDirtyRectTracker` 将同帧脏区合并并向外安全扩张 4 DIP 抗锯齿余量后通过 `canvas.ClipRect(...)` 裁剪光栅化范围；
- 发生窗口缩放、重新布局、打开浮层、启用半透明系统材质或脏区面积超过阈值时自动回退全屏重绘，确保画面无残影。

### 8.2 HarfBuzz 排版、多帧动图与多图层彩色 SVG

- **HarfBuzz 复杂文字塑形（`SkiaHarfBuzzTextShaper`）**：按需自动介入 RTL（阿拉伯语/希伯来语）、印度语系/泰语组合字符、Emoji ZWJ 复合表情与编程连字，内置线程安全 LRU 缓存并在极简环境优雅回退 `SKFont`；
- **多帧动图播放（`SkiaAnimatedImageDecoder`）**：`MacImage` 直接播放 GIF 与动态 WebP，支持 `PlayAnimation` 暂停/继续与 `ResetAnimation()`；
- **完整多图层彩色 SVG（`MacSvgDocument`）**：支持 `<svg viewBox>`、`<defs>`、线性/径向渐变、`<clipPath>`、分组变换与全部基础矢量图元，可通过 `MacSvgIcon.FromSvgXml(...)` 或 `MacSvgIcon.FromSvgFile(...)` 直接加载。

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

官方独立模板 NuGet 包 **`MacUI.Sharp.Templates`**（当前版本 **`0.5.0-rc.4`**）内置两套开箱即用的 C# 桌面项目模板，在 `V0.5-RC4` 中均已升级为：
- 单包引用 **`MacUI.Sharp.Desktop`** 与零反射 **`MacDesktopApp.Create()`** 启动入口；
- Windows 默认 `<OutputType>WinExe</OutputType>` 无控制台黑框，自动包含 Per-Monitor V2 高分屏 `app.manifest`、`.NET Framework 4.8` `App.config` 与 ClearType 清晰文字；
- 新增 **`--aot`** 参数开关，可在 `.NET 8–11` 项目中一键生成 NativeAOT 就绪工程配置。

| 模板短名称 | 适用场景 | 内置示例内容 |
| :--- | :--- | :--- |
| **`macui-app`** | 标准桌面应用起步 | 侧边栏导航、Classic/Liquid Glass 主题与深浅色切换、消息提示、通知与弹窗 |
| **`macui-mvvm`** | MVVM 多窗口工作台 | `MacBindableObject`、`MacObservableProperty`、`MacRelayCommand`、`MacFileDialog` 与 `MacWindowManager` |

### 安装模板并新建项目

```bash
# 1. 安装官方模板包（V0.5-RC4）
dotnet new install MacUI.Sharp.Templates::0.5.0-rc.4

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
