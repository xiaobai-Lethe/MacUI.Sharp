# V0.2 平台能力、引擎升级与项目脚手架

本文介绍 **MacUI.Sharp** 自 `V0.2-RC` 引入并在 **`V0.5-RC`** 持续演进的 **Windows（Win32）** 与 **Linux（X11 / 原生 Wayland）** 桌面原生能力、图形渲染API升级、无障碍访问、轻量 MVVM 绑定以及官方 `dotnet new` 项目脚手架模板。

所有示例均同时兼容 **`.NET Framework 4.8`** 与 **`.NET 8 / 9 / 10 / 11`**，并可在无头自动化测试环境中安全运行。

---

## 目录

1. [原生文件选择器与文件拖放](#_1-原生文件选择器与文件拖放)
2. [多窗口管理与关闭拦截](#_2-多窗口管理与关闭拦截)
3. [窗口图标、任务栏进度、系统材质与主题跟随](#_3-窗口图标、任务栏进度、系统材质与主题跟随)
4. [原生子控件嵌入（WebView2 / VLC）](#_4-原生子控件嵌入-webview2-vlc)
5. [窗口快捷键管理](#_5-窗口快捷键管理)
6. [脏矩形局部重绘](#_6-脏矩形局部重绘)
7. [HarfBuzz 排版、多帧动图与彩色 SVG](#_7-harfbuzz-排版、多帧动图与彩色-svg)
8. [无障碍访问（UIA / AT-SPI2）](#_8-无障碍访问-uia-at-spi2)
9. [Linux 原生 Wayland 可选启用](#_9-linux-原生-wayland-可选启用)
10. [零样板 MVVM 绑定（MacBindableObject）](#_10-零样板-mvvm-绑定-macbindableobject)
11. [官方项目脚手架模板（dotnet new）](#_11-官方项目脚手架模板-dotnet-new)

---

## 1. 原生文件选择器与文件拖放

### 1.1 系统原生文件 / 目录选择器（`MacFileDialog`）

`Win32PlatformHost` 与 `LinuxPlatformHost` 启动时会自动向 `MacFileDialog` 注册各自的系统对话框实现：
- **Windows**：文件选择调用 `comdlg32.dll`（`GetOpenFileNameW` / `GetSaveFileNameW`），目录选择采用现代 Vista+ COM `IFileOpenDialog`（`FOS_PICKFOLDERS`），并在 MTA 线程调用时自动封送至专用 STA 线程防死锁。
- **Linux**：优先接入现代桌面的 **XDG Desktop Portal** 原生文件选择器，在无 Portal 环境下自动探测并优雅回退至 `zenity` 或 `kdialog`（无 shell 拼接风险）。

业务代码只需通过统一的 `MacFileDialog` 静态入口调用：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;

// 1. 打开单个文件
var filters = new[]
{
    new MacFileDialogFilter("图片文件", "png", "jpg", "jpeg", "gif", "webp", "svg"),
    new MacFileDialogFilter("所有文件", "*")
};

MacFileDialogResult openResult = MacFileDialog.OpenFile(
    title: "选择要导入的图片",
    filters: filters);

if (openResult.Confirmed && openResult.FirstPath != null)
{
    MacMessage.Success($"已选择：{openResult.FirstPath}");
}

// 2. 多选文件
MacFileDialogResult multiResult = MacFileDialog.OpenFiles(new MacOpenFileOptions
{
    Title = "批量导入文档",
    AllowMultiple = true,
    Filters = new[] { new MacFileDialogFilter("Markdown 文档", "md", "txt") }
});

// 3. 保存文件
MacFileDialogResult saveResult = MacFileDialog.SaveFile(
    title: "导出报表",
    suggestedFileName: "summary-2026.json",
    filters: new[] { new MacFileDialogFilter("JSON 文件", "json") },
    defaultExtension: "json");

// 4. 选择文件夹
MacFileDialogResult folderResult = MacFileDialog.OpenFolder("选择工作区目录");
```

同时还提供 `OpenFileAsync`、`SaveFileAsync` 与 `OpenFolderAsync` 异步包装；在单元测试中可通过 `MacFileDialog.RegisterProvider(mockProvider)` 注入模拟实现。

### 1.2 操作系统文件拖放（`FilesDropped`）

从 Windows 资源管理器或 Linux 文件管理器直接拖入一个或多个文件到窗口（或从应用内向外部/控件间拖出）时：
- **Windows** 支持 NativeAOT 兼容的 OLE `IDropTarget` / `DoDragDrop` 双向拖放并兼容 `WM_DROPFILES`；
- **Linux** 通过 X11 实时 `XDND` 协议支持双向拖放与 `text/uri-list`（RFC 8089 `file://` URI）解码；
- **应用内拖拽与富格式剪贴板**：`V0.5-RC` 新增 **`MacDragDropManager`** 应用内拖拽引擎与 **`IRichClipboard`**（支持图片、HTML 片段与文件列表读写）。

拖放事件会先命中鼠标位置下的目标控件，沿视觉树向上调用 `MacElement.OnFilesDropped(MacFileDropEventArgs)`（设置 `e.Handled = true` 可阻止继续冒泡），随后触发窗口级 `root.FilesDropped`：

```csharp
root.FilesDropped += e =>
{
    if (e.Files.Count == 0)
        return;

    MacMessage.Info($"拖入了 {e.Files.Count} 个文件：{e.Files[0]}");
};
```

如果自定义控件需要单独接收文件，只需重写 `OnFilesDropped`：

```csharp
protected override void OnFilesDropped(MacFileDropEventArgs e)
{
    if (e.Files.Count > 0)
    {
        LoadFile(e.Files[0]);
        e.Handled = true;
    }
}
```

---

## 2. 多窗口管理与关闭拦截

### 2.1 多窗口与模态子窗口（`MacWindowManager`）

通过 `MacApp.Create().Run()` 启动应用后，`MacWindowManager` 会自动绑定当前平台宿主。之后你可以在任意按钮或命令里打开独立工具窗口或居中模态对话框，所有受管窗口都会：
- 自动同步 `MacConfig` 的深浅色、经典/液态玻璃风格、强调色、语言与窗口背景材质；
- 在获得焦点时自动切换 `MacUIContext`，让 `MacMessage` / `MacNotification` / `MacModal` 始终显示在当前激活窗口；
- 在窗口关闭时自动释放配置订阅与底层窗口资源。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;

// 打开可调整大小的独立工具子窗口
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

// 打开固定尺寸的模态对话框窗口
MacWindowManager.OpenDialog(
    title: "偏好设置",
    contentFactory: dialogRoot => BuildPreferencesView(dialogRoot),
    width: 520,
    height: 380,
    owner: mainRoot);

// 查询全部打开的受管窗口，或一键关闭全部子窗口
int openCount = MacWindowManager.Windows.Count;
```

> `V0.5-RC` 进一步扩展了窗口与多屏能力：通过 **`IAdvancedWindowCapability`** 可控制窗口位置、无边框真全屏、置顶（Topmost）、透明度（Opacity）、点击穿透及最小/最大尺寸限制；通过 **`MacScreen`** 可枚举多显示器边界、工作区、DPI 与刷新率；通过 **`IOsPopupWindow`** 支持跨窗体独立 OS 顶层浮层弹窗，不再受主窗边界裁切。

### 2.2 可取消窗口关闭拦截（`Closing`）

无论是点击左上角红色关闭按钮、按 `Alt+F4`，还是代码调用 `Close()`，关闭前都会先触发 `Closing` 事件。将 `e.Cancel = true` 即可拦截关闭并提示保存：

```csharp
bool hasUnsavedChanges = true;

MacApp.Create()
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

也可以直接订阅 `root.Closing += e => { ... }`。

---

## 3. 窗口图标、任务栏进度、系统材质与主题跟随

V0.2 为 `MacWindowRoot`、`MacAppBuilder` 与 `MacConfig` 补齐了一组常用的系统级窗口外观集成 API：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

MacImageSource appIcon = MacImageSource.FromFile("assets/icon.png");

MacApp.Create()
    .UseTitle("MacUI.Sharp Studio")
    .UseIcon(appIcon)                           // 设置任务栏与窗口图标
    .UseBackdrop(MacWindowBackdropType.Mica)    // Windows 11 Mica / Acrylic / Tabbed，Linux KDE Blur
    .FollowSystemTheme(true)                    // 自动跟随系统浅色 / 深色外观
    .UseContent(root => BuildMainView(root))
    .Run();
```

### 3.1 运行时动态控制

- **窗口图标**：`root.SetWindowIcon(icon)`（Windows 写入大/小 `HICON`，Linux 写入 EWMH `_NET_WM_ICON`）。
- **任务栏进度条**：`root.SetTaskbarProgress(state, progress)`，Windows 通过 `ITaskbarList3` 显示进度条状态：
  ```csharp
  root.SetTaskbarProgress(MacTaskbarProgressState.Normal, 0.65);        // 65% 绿色进度
  root.SetTaskbarProgress(MacTaskbarProgressState.Indeterminate);       // 不确定进度动画
  root.SetTaskbarProgress(MacTaskbarProgressState.Paused, 0.65);        // 暂停（黄色）
  root.SetTaskbarProgress(MacTaskbarProgressState.Error, 0.65);         // 失败（红色）
  root.SetTaskbarProgress(MacTaskbarProgressState.None);                // 清除任务栏进度
  ```
- **窗口背景材质**：支持 `None`、`Mica`、`MicaAlt`、`Acrylic` 与 `Tabbed`，可通过 `MacConfig.SetBackdrop(...)` 一次同步到全部受管窗口，或用 `root.SetBackdrop(...)` 单独设置。
- **跟随系统深浅色**：打开 `MacConfig.FollowSystemTheme = true` 后，Windows 实时监听注册表 `AppsUseLightTheme` 变更，Linux 监听 XDG Desktop Portal / `gsettings` / `GTK_THEME`，切换系统外观时窗口立即自动刷新。

---

## 4. 原生子控件嵌入（WebView2 / VLC）

当业务需要把浏览器内核（如 **WebView2** / CEF）、视频播放器（如 **LibVLC** / mpv）或遗留原生子窗口嵌进 MacUI.Sharp 界面时，可以使用 **`MacNativeControlHost`**：

```csharp
using MacUI.Sharp.Controls;

var webViewSlot = new MacNativeControlHost(
    placeholderText: "正在加载内嵌浏览器...")
{
    Height = 420f,
    CornerRadius = 12f
};

// 拿到原生子窗口句柄（Windows HWND 或 Linux X11 Window）后挂载即可：
// webViewSlot.Attach(nativeChildHwnd);
```

核心行为说明：
- **Windows**：通过 `Win32NativeChildHost` 自动修正 `WS_CHILD | WS_CLIPSIBLINGS` 样式并调用 `SetParent` + `SetWindowPos`。
- **Linux X11**：通过 `X11NativeChildHost` 调用 `XReparentWindow`、`XMoveResizeWindow` 与 `XMapWindow` / `XUnmapWindow`。
- **自动高分屏对齐与可见性同步**：每次布局、窗口缩放或 DPI 变化时，`MacNativeControlHost` 自动按 `DpiScale` 将逻辑 DIP 区域换算为物理像素坐标并同步给原生子句柄；切换页面、父容器隐藏或滚动出视口时会自动隐藏原生子窗，避免悬空穿帮。
- **离线 / 未挂载预览**：未绑定句柄或运行在无头截图/测试模式时，自动绘制圆角占位卡片，不会抛异常。

---

## 5. 窗口快捷键管理

每个 `MacWindowRoot` 都内置了 `Hotkeys`（`MacHotkeyManager`），也可以在 `MacAppBuilder` 链式配置阶段直接注册：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;

MacApp.Create()
    .UseTitle("快捷键示例")
    .UseHotkey(MacKey.D, MacKeyModifiers.Control | MacKeyModifiers.Shift, () => MacConfig.ToggleDarkMode(), id: "toggle-dark")
    .UseHotkey(MacKey.G, MacKeyModifiers.Control | MacKeyModifiers.Shift, () => MacConfig.ToggleLiquidGlass(), id: "toggle-glass")
    .UseContent(root =>
    {
        // 运行时动态注册并获得 IDisposable 句柄，释放即自动注销
        IDisposable tempHotkey = root.Hotkeys.Register(
            MacKey.S,
            MacKeyModifiers.Control,
            () => MacMessage.Success("已保存文档（Ctrl+S）"),
            id: "save-doc");

        return BuildPage(root, tempHotkey);
    })
    .Run();
```

如果使用相同 `id` 再次注册，会自动替换旧绑定；调用 `root.Hotkeys.Unregister("save-doc")` 或释放返回的 `IDisposable` 即可精准移除。

---

## 6. 脏矩形局部重绘

V0.2 在 `MacWindowRoot` 中引入了 **`MacDirtyRectTracker`** 与默认开启的 **`EnablePartialRepaint`** 局部重绘机制：

- 控件局部状态更新（如悬浮高亮、开关滑动、光标闪烁或局部文字刷新）会调用 `InvalidateVisual(dirtyBounds)` 将脏矩形上报到根节点；
- 渲染阶段 `MacDirtyRectTracker` 将同帧多个小更新合并为一个边界矩形，向外安全扩张 4 DIP 抗锯齿余量后通过 `canvas.ClipRect(...)` 裁剪光栅化范围；
- 当发生窗口缩放、重新布局、打开浮层/弹窗、启用半透明系统材质，或脏区域面积超过视口阈值时，自动无缝回退至全屏重绘，保证画面绝无残影。

可以在代码中按需开关或读取统计指标：

```csharp
root.EnablePartialRepaint = true; // 默认即为 true

Console.WriteLine($"累计局部重绘帧数：{root.PartialRepaintFrameCount}");
Console.WriteLine($"上一帧是否局部重绘：{root.LastFrameWasPartialRepaint}");
```

---

## 7. HarfBuzz 排版、多帧动图与彩色 SVG

### 7.1 HarfBuzz 复杂文字塑形（`SkiaHarfBuzzTextShaper`）

`MacUI.Sharp.Skia` 新增了基于 `SkiaSharp.HarfBuzz`（`SKShaper`）的复杂文字塑形器，按需自动介入以下场景：
- 阿拉伯语、希伯来语等 RTL（从右到左）文字及印度语系/泰语等复杂文字组合；
- Emoji ZWJ 复合表情（如家庭、职业、肤色修饰符）；
- 编程字体连字与常见印刷连字。

内置按字体句柄的线程安全 LRU 缓存（默认上限 64）；在缺少本地 HarfBuzz 运行时依赖的极简环境中会自动优雅回退至标准 `SKFont` 测量，不会影响应用启动。

### 7.2 多帧动图播放（GIF / 动态 WebP）

`MacImage` 现已内置动画帧调度器，配合 `SkiaAnimatedImageDecoder`（基于 SkiaSharp `SKCodec`）可直接播放多帧 GIF 与动态 WebP，也支持程序化构造帧序列：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

// 直接加载 GIF 或动态 WebP 文件，MacImage 会自动识别并按帧时长播放
var gifView = new MacImage(MacImageSource.FromFile("assets/loading.gif"))
{
    Width = 96f,
    Height = 96f,
    CornerRadius = new MacCornerRadius(14f),
    PlayAnimation = true
};

// 随时暂停、继续或回到第一帧
gifView.PlayAnimation = false;
gifView.ResetAnimation();
```

### 7.3 完整多图层彩色 SVG（`MacSvgDocument`）

除了原有的单色 SVG `d` 路径预设，`MacSvgIcon` 现在通过纯 C# 的 `MacSvgDocument` 解析器支持渲染**完整多图层彩色 SVG 文档**，覆盖 `<svg viewBox>`、`<defs>`、`<linearGradient>`、`<radialGradient>`、`<clipPath>`、`<g>` 分组、`<rect>` / `<circle>` / `<ellipse>` / `<line>` / `<polyline>` / `<polygon>` / `<path>` 及 `translate/scale/rotate` 变换：

```csharp
using MacUI.Sharp.Controls;

// 从 SVG XML 字符串加载彩色图标
MacSvgIcon brandLogo = MacSvgIcon.FromSvgXml(svgXmlString, size: 64f);

// 或直接从磁盘 .svg 文件加载
MacSvgIcon badgeIcon = MacSvgIcon.FromSvgFile("assets/brand-logo.svg", size: 48f);
```

---

## 8. 无障碍访问（UIA / AT-SPI2）

为了更好地配合读屏软件与桌面自动化工具，V0.2 建立了跨平台无障碍语义树：

- **核心语义树（`MacAccessibilityTreeBuilder`）**：自动从 `MacWindowRoot` 收集每个可见控件的角色（`MacAccessibilityRole`）、名称、当前值、勾选状态、边界框与焦点状态。窗口绑定平台宿主时会自动挂载 `window.AccessibilityProvider`。
- **Windows 端（`Win32AccessibilityProvider`）**：实现 `IRawElementProviderSimple` / `IRawElementProviderFragment` / `IRawElementProviderFragmentRoot` COM 接口，接入 Windows UI Automation（旁白 Narrator、NVDA、Inspect 等工具）。
- **Linux 端（`LinuxAccessibilityBridge`）**：将无障碍节点映射为 AT-SPI2 角色、状态集与 D-Bus 对象路径，配合 Orca 读屏与辅助工具使用。

在任意控件上都可以通过属性自定义读屏文案：

```csharp
var submitBtn = new MacPushButton("提交订单", MacButtonVariant.Primary)
{
    AccessibilityName = "提交当前购物车订单",
    AccessibilityHelpText = "按回车或空格确认提交"
};
```

---

## 9. Linux 原生 Wayland 可选启用

在 Linux 桌面上，`MacUI.Sharp.Linux` 默认继续使用兼容性最广的 **X11** 宿主；如果希望在 GNOME / KDE / wlroots 等现代 Wayland 会话下直接启用原生 Wayland 窗口（`WaylandWindow`），只需显式开启 **`PreferWayland()`**：

```csharp
MacApp.Create()
    .UseTitle("Linux Wayland 示例")
    .PreferWayland(true)
    .UseContent(root => new MacLabel("当前渲染后端：" + root.ActiveBackendLabel))
    .Run();
```

底层行为：
- 启动时先检查 `WAYLAND_DISPLAY` 会话并探测 `libwayland-client.so.0`；
- `V0.5-RC` 中 `WaylandWindow` 完整接入真实原生 Wayland 交互协议（`wl_compositor`、`xdg_toplevel`、`wl_shm`、`wl_egl_window`、`wl_seat` 指针与键盘），按 `WaylandEgl` → `WaylandShm` 选择渲染API，保留透明圆角、高分屏 DPI 缩放、关闭拦截、系统主题监听与 AT-SPI2 桥接；同时 `LinuxTrayIcon` 支持 X11 XEmbed 托盘与 StatusNotifierItem（SNI）探测；
- 若当前环境不是 Wayland 会话（或缺少 `libwayland-client`），会**自动无缝回退至 X11 宿主**，不会报错退出。

---

## 10. 零样板 MVVM 绑定（`MacBindableObject`）

不想手写重复的 `INotifyPropertyChanged` 样板代码或手动同步控件属性时，可以直接继承 `MacBindableObject` 并使用一行绑定扩展：

```csharp
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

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

在界面中直接一行完成单向或防循环双向绑定（每个方法均返回 `IDisposable` 方便按页面生命周期统一释放）：

```csharp
var vm = new ProfileViewModel();

var greetingLabel = new MacLabel();
IDisposable sub1 = greetingLabel.BindText(vm, nameof(ProfileViewModel.Greeting), m => m.Greeting);

var nameField = new MacTextField("输入昵称...");
IDisposable sub2 = nameField.BindText(
    vm,
    nameof(ProfileViewModel.UserName),
    m => m.UserName,
    (m, text) => m.UserName = text);

var notifySwitch = new MacSwitch(false, "开启桌面提醒");
IDisposable sub3 = notifySwitch.BindIsOn(
    vm,
    nameof(ProfileViewModel.NotificationsEnabled),
    m => m.NotificationsEnabled,
    (m, on) => m.NotificationsEnabled = on);
```

内置支持 `BindText`（`MacLabel` / `MacPushButton` / `MacTextField` / `MacTextArea`）、`BindChecked`（`MacCheckBox`）、`BindIsOn`（`MacSwitch`）、`BindValue`（`MacSlider` / `MacProgressBar`）、`BindEnabled` 与 `BindVisible`。`V0.5-RC` 还补齐了全交互控件 `ICommand` 绑定、异步防重入 **`MacAsyncRelayCommand`**、集中管理订阅释放的 **`MacBindingScope`**，以及基于 **`INotifyDataErrorInfo`** 的实时验证与 **`MacForm`** 表单校验组件。

---

## 11. 官方项目脚手架模板（`dotnet new`）

V0.2 同步发布了独立的官方模板 NuGet 包 **`MacUI.Sharp.Templates`**，内置两套即装即用的 C# 项目模板，均已自动配置 Windows `app.manifest`（Per-Monitor V2 高分屏）、`.NET Framework 4.8` `App.config` 与 ClearType 清晰文字：

| 模板短名称 | 适用场景 | 内置示例内容 |
| :--- | :--- | :--- |
| **`macui-app`** | 标准桌面应用起步 | 侧边栏导航、主题/深浅色切换、消息提示、通知与弹窗 |
| **`macui-mvvm`** | MVVM 多窗口工作台 | `MacBindableObject`、`MacObservableProperty`、`MacRelayCommand`、`MacFileDialog` 与 `MacWindowManager` |

### 安装模板并新建项目

> 提示：如果在现有项目中手动接入 MacUI.Sharp，推荐直接一键安装聚合包 `dotnet add package MacUI.Sharp.Desktop --version 0.5.0-rc.1`，即可自动拉取核心库、Skia 渲染API 与 Windows / Linux 原生桌面后端。

```bash
# 1. 安装官方模板包
dotnet new install MacUI.Sharp.Templates::0.5.0-rc.1

# 2. 创建标准桌面应用（默认 net10.0、简体中文）
dotnet new macui-app -n MyMacApp

# 3. 或创建 MVVM 多窗口项目，并指定目标框架与初始语言
dotnet new macui-mvvm -n MyStudioApp -f net8.0 --lang zh-CN

# 支持的目标框架：net48 | net8.0 | net9.0 | net10.0 | net11.0
# 支持的初始语言：zh-CN | en-US

# 4. 运行项目
cd MyMacApp
dotnet run
```

如需卸载模板包：

```bash
dotnet new uninstall MacUI.Sharp.Templates
```
