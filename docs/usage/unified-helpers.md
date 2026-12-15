# 统一快捷封装指南（`MacUI.Sharp.Facades` 与桌面工具集）

写日常桌面应用时，大量代码其实是重复样板：初始化平台宿主、配置窗口参数、多窗口同步主题、挂载 Toast / 通知中心 / 抽屉层、后台线程回切 UI、输入框防抖、跨页面通信、管理拖拽与富格式剪贴板、查询多显示器拓扑、回收 MVVM 绑定订阅、组织表单校验或检索内置图标。

在 **MacUI.Sharp `V0.9-RC2`（`0.9.0-rc.2`）** 中，框架借鉴 **AntdUI** 与 **Avalonia** 的开发体验，把这些高频能力收拢成一组直观、一致且兼容 **`.NET Framework 4.8` 与 `.NET 8–11`（含 NativeAOT / 裁剪）** 的快捷入口：

| 入口类型 | 所属命名空间 | 解决什么问题 | 典型写法 |
| :--- | :--- | :--- | :--- |
| `MacDesktopApp` / `MacApp` / `MacAppBuilder` | `MacUI.Sharp.Desktop` / `Facades` | 零反射链式启动 Windows / Linux 桌面窗口，内置流式桌面选项，NativeAOT 就绪 | `MacDesktopApp.Create().WithMaxWindowSize(1600, 1000).Run()` |
| `MacFluentExtensions` | `MacUI.Sharp.Core` | 全系列控件链式声明式配置（提示、无障碍 ID、样式表、路由事件、和弦快捷键、布局定位与控件快捷属性） | `btn.WithTooltip("保存", "Ctrl+S").WithClass("primary")` |
| `MacFrameworkInfo` | `MacUI.Sharp.Diagnostics` | NativeAOT 安全的框架版本、官方包清单、支持平台与一键单行诊断横幅 | `MacFrameworkInfo.FormatDiagnosticBanner()` |
| `MacConfig` | `MacUI.Sharp.Facades` | 线程安全全局管理主题、液态玻璃光学折射、次像素几何、动态 DPI 广播、强调色、语言、性能模式与帧率 | `MacConfig.SetDarkMode(true)` |
| `MacWindowManager` | `MacUI.Sharp.Facades` | 多窗口与模态窗口协调，以及跨平台任务栏提醒闪烁、状态角标与动态最大窗口尺寸约束 | `MacWindowManager.FlashWindow(root)` |
| `MacMessage` | `MacUI.Sharp.Facades` | 一行弹出顶部居中轻提示胶囊（Toast） | `MacMessage.Success("保存成功")` |
| `MacNotification` | `MacUI.Sharp.Facades` | 一行弹出右上角通知卡片，支持自定义操作按钮 | `MacNotification.Info("构建完成", ...)` |
| `MacModal` | `MacUI.Sharp.Facades` | 一行弹出提示框、确认框、危险操作确认框或顶部 Sheet | `MacModal.Confirm("确认退出？", ...)` |
| `MacDrawerHost` | `MacUI.Sharp.Facades` | 一行从窗口任意边缘滑出抽屉面板 | `MacDrawerHost.Open("属性", panel)` |
| `MacDispatcher` | `MacUI.Sharp.Facades` | 后台卸载与自动回切 UI 线程，内置防抖（Debounce）与节流（Throttle） | `MacDispatcher.Debounce("search", 250, ...)` |
| `MacEventHub` | `MacUI.Sharp.Facades` | 轻量强类型事件总线，用于页面与组件间解耦通信 | `MacEventHub.Publish(new ProjectOpened(...))` |
| `MacDragDrop` / `MacDataObject` | `MacUI.Sharp.Input` / `Abstractions` | 应用内与跨进程 OS（Win32 OLE / Linux Xdnd / Wayland）统一拖拽 | `MacDragDrop.DoDragDrop(source, data)` |
| `IRichClipboard` | `MacUI.Sharp.Abstractions` | 读写纯文本、HTML、图片、文件列表及自定义格式剪贴板数据 | `rich.SetDataObject(payload)` |
| `MacScreen` | `MacUI.Sharp.Abstractions` | 跨平台多显示器枚举，查询分辨率、工作区、DPI 与刷新率 | `MacScreen.FromWindow(window)` |
| `MacBindingScope` / `MacAsyncRelayCommand` | `MacUI.Sharp.Binding` | 绑定订阅自动随视觉树释放；防重入、可取消的异步 `ICommand` | `sub.DisposeWith(panel)` / `new MacAsyncRelayCommand(...)` |
| `MacForm` / `MacFormField` | `MacUI.Sharp.Controls` | 声明式表单布局、同步/异步校验、提交按钮联动与首错自动滚入聚焦 | `form.AddField(...).BindSubmitButton(btn)` |
| `MacIconCatalog` | `MacUI.Sharp.Controls` | 342 个内置苹果风格矢量图标的分类浏览、关键词搜索与零反射解析 | `MacIconCatalog.Search("git")` |
| `MacFileDialog` / `MacHotkeyManager` | `MacUI.Sharp.Facades` | 原生文件框与窗口快捷键（详见[桌面平台能力、NativeAOT 与脚手架](./v02-platform-and-dx.md)） | `MacFileDialog.OpenFile("选择文件")` |

下面按实际开发中的使用顺序逐项展开示例。

---

## 1. 用 `MacDesktopApp.Create()` 与 `.UseDesktopPlatform()` 启动桌面应用

使用一键聚合包 **`MacUI.Sharp.Desktop`（`0.7.0-rc.4`）** 时，推荐直接使用 **`MacDesktopApp.Create()`**（或在现有 `MacApp.Create()` 上链式调用 **`.UseDesktopPlatform()`**）。

它会自动为当前操作系统注册原生宿主（Windows 为 `Win32PlatformHost`，Linux 为 `LinuxPlatformHost`），同时自动挂载 `MacFeedbackHost`、`MacConfig`、`MacUIContext` 与 `MacDispatcher`：

- **零反射且 NativeAOT / 裁剪就绪**：在 `.NET 8–11` 上通过直接的 `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()` 分支让 ILLink 与 NativeAOT 编译期常量折叠，发布单平台产物时自动裁掉另一操作系统的平台后端，避免裸调用 `MacApp.Create().Run()` 在裁剪后找不到宿主的问题。
- **单平台模块化包同样支持**：如果只单独安装了 `MacUI.Sharp.Win32` 或 `MacUI.Sharp.Linux`，对应改用 `MacApp.Create().UseWin32()` 或 `MacApp.Create().UseLinux()` 即可。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

MacDesktopApp.Create()
    .UseTitle("Hello MacUI.Sharp", "V0.7-RC4 统一入口示例")
    .UseSize(960, 640, minWidth: 640, minHeight: 420)
    .UseHighDpi(true)
    .UseTextRendering(MacTextRenderingMode.Auto)
    .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
    .UseLanguage(MacLocalization.ChineseSimplified)
    .UseMinimizeEffect(MacWindowMinimizeEffect.Genie)
    .UseContent(root =>
    {
        var darkSwitch = new MacSwitch(false, "深色模式");
        darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

        var toastBtn = new MacPushButton("弹出提示", MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Sparkles
        };
        toastBtn.Clicked += () => MacMessage.Success("你好，MacUI.Sharp V0.7-RC4！");

        return new MacCard("欢迎使用 MacUI.Sharp", "V0.7-RC4 (0.7.0-rc.4)")
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(darkSwitch, toastBtn)
        }.WithMargin(24f);
    })
    .Run();
```

如果已有代码基于 `MacApp.Create()` 构建，只需在链式开头加上 **`.UseDesktopPlatform()`** 即可等价升级为 NativeAOT 零反射引导：

```csharp
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;

MacApp.Create()
    .UseDesktopPlatform()
    .UseTitle("现有项目接入示例")
    .UseSize(1024, 680)
    .UseContent(root => new MacLabel("已零反射绑定当前桌面平台宿主"))
    .Run();
```

### Series 0.6 / 0.7 桌面流式快捷配置（`MacDesktopApp` 扩展）

围绕高分屏视觉与桌面窗口约束，`MacUI.Sharp.Desktop` 在 `MacDesktopApp` 启动链上额外提供了 4 个零样板流式快捷方法，免去在 `ConfigureWindow` 中手写能力接口转换与重复配置 `MacConfig`：

| 流式方法 | 对应能力与默认行为 |
| :--- | :--- |
| `WithMaxWindowSize(int maxWidth, int maxHeight)` | 设定窗口最大逻辑尺寸上限（单位为 DIP，`<= 0` 自动钳制为 `0` 表示该轴不限制），在原生窗口创建前写入 `MacWindowOptions` 并同步至 `IWindowSizeConstraintsCapability`（Windows `WM_GETMINMAXINFO`、Linux X11 `PMaxSize` 与原生 Wayland `xdg_toplevel` 约束） |
| `WithSnapLayoutHitTest(bool enabled = true)` | 控制自绘无边框标题栏绿色最大化按钮是否启用 Windows 11 贴靠布局（Snap Layouts）命中测试（对应 `MacWindowRoot.EnableSnapLayoutHitTest`，默认 `true`）；Linux 下自动安全忽略 |
| `WithLiquidGlassRefraction(bool enabled = true, float strength = 0.35f)` | 启动阶段直接配置 Liquid Glass SkSL 光学边缘折射开关与强度（同步写入 `MacConfig.LiquidGlassRefractionEnabled` 与 `MacConfig.LiquidGlassRefractionStrength`，强度钳制在 `[0..1]`，默认 `0.35f`，非有限值会被忽略） |
| `WithPreferredSubpixelGeometry(MacSubpixelGeometry geometry)` | 指定不透明表面文字抗锯齿的首选 LCD 次像素排列（同步写入 `MacConfig.PreferredSubpixelGeometry`，默认 `MacSubpixelGeometry.Auto`） |

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Theme;

MacDesktopApp.Create()
    .UseTitle("Studio Workspace", "Series 0.6 & 0.7 流式配置")
    .UseSize(1120, 720, minWidth: 720, minHeight: 480)
    .WithMaxWindowSize(1920, 1200)
    .WithSnapLayoutHitTest(true)
    .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
    .WithLiquidGlassRefraction(true, 0.45f)
    .WithPreferredSubpixelGeometry(MacSubpixelGeometry.Auto)
    .UseContent(_ => new MacLabel("已启用最大窗口约束、Win11 贴靠布局、光学边缘折射与次像素自适应"))
    .Run();
```

### 常用链式配置项速查

- **窗口标题与尺寸**：`UseTitle(title, subtitle?)`、`UseSize(width, height, minWidth?, minHeight?)`、`WithMaxWindowSize(maxWidth, maxHeight)`、`UsePosition(x, y)`、`UseBorderlessChrome(bool)`、`UseResizable(bool)`、`WithSnapLayoutHitTest(bool)`、`UseCanMinimize(bool)`、`UseCanMaximize(bool)`。
- **高级窗口状态**：`UseTopMost(bool)`、`UseShowInTaskbar(bool)`、`UseFullscreen(bool)`、`UseWindowOpacity(float)`、`UseClickThrough(bool)`。
- **视觉与系统集成**：`UseTheme(...)`、`WithLiquidGlassRefraction(bool, float)`、`WithPreferredSubpixelGeometry(MacSubpixelGeometry)`、`UseLanguage(...)`、`UseHighDpi(bool)`、`UseTextRendering(MacTextRenderingMode)`、`UseIcon(MacImageSource)`、`UseBackdrop(MacWindowBackdropType)`、`FollowSystemTheme(bool)`、`UseMinimizeEffect(effect, durationMs)`、`UseMaximizeEffect(effect, durationMs)`。
- **平台与渲染API策略**：`PreferWayland(bool)`（Linux 优先启用原生 Wayland）、`UsePerformanceMode(MacPerformanceMode)`、`UseTargetFps(int)`、`UseFrameRateMode(MacFrameRateLimitMode, int)`、`UseUnlimitedFrameRate(bool)`、`UseRenderOnDemand(bool)`、`UseSoftwareRenderer(bool)`。
- **交互与宿主扩展**：`OnClosing(handler)`、`UseHotkey(key, modifiers, handler, id?)`、`UseSidebar(root => sidebar)`、`UseContent(root => content)`、`ConfigureWindow((root, window) => ...)`、`UseHost(host)` / `UseHostFactory(factory)`。

### 无头构建：`BuildRoot()`

写单元测试或离线渲染截图时不需要打开真实操作系统窗口，将末尾的 `.Run()` 换为 `.BuildRoot()`（或带确定性清理句柄的 `BuildRoot(out IDisposable binding)`）即可获得完整装配好的 `MacWindowRoot`：

```csharp
MacWindowRoot root = MacApp.Create()
    .UseTitle("Headless Test")
    .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass)
    .UseContent(new MacLabel("离线渲染内容"))
    .BuildRoot(out IDisposable binding);

using (binding)
{
    MacMessage.Info("测试消息");
}
```

---

## 2. 全局配置中心：`MacConfig`

`MacConfig` 以线程安全的方式集中管理主题、语言、文字渲染API模式、性能策略、帧率限制与窗口过渡效果。凡是通过 `MacDesktopApp` / `MacApp` 启动，或调用 `MacConfig.AttachWindow(root, platformWindow)` 挂载过的窗口，配置变更时都会**自动同步刷新**（Windows 11 下同步更新深色标题栏 DWM 提示）。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Theme;

// 切换明暗模式（保留当前视觉风格和强调色）
MacConfig.SetDarkMode(true);
MacConfig.ToggleDarkMode();

// 切换经典 Sequoia / 液态玻璃风格
MacConfig.SetVisualStyle(MacVisualStyle.LiquidGlass);
MacConfig.ToggleLiquidGlass();

// 修改强调色或一次性设置完整主题
MacConfig.SetAccent(MacAccentColor.Purple);
MacConfig.SetTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Green);

// 切换语言（直接与 MacLocalization.Current 同步并触发重绘）
MacConfig.Language = MacLocalization.ChineseSimplified;
MacConfig.ToggleLanguage();

// 调整窗口最小化动画与高分屏文字渲染模式
MacConfig.SetMinimizeEffect(MacWindowMinimizeEffect.Genie, durationMs: 360);
MacConfig.SetTextRenderingMode(MacTextRenderingMode.ClearTypeGridFit);

// 跟随系统外观 & 全局窗口背景材质（None / Mica / MicaAlt / Acrylic / Tabbed）
MacConfig.FollowSystemTheme = true;
MacConfig.SetBackdrop(MacWindowBackdropType.Mica);

// 性能模式与动画帧率控制（HighQuality / Balanced / PowerSaver；支持自由解锁帧率）
MacConfig.PerformanceMode = MacPerformanceMode.Balanced;
MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.FixedCap, targetFps: 144);
MacConfig.UnlockFrameRate = true; // 解锁无上限并自动关闭 VSync（静止画面仍 0 FPS 休眠）

// 监听全局变化
MacConfig.ThemeChanged += theme => Console.WriteLine($"当前主题：{theme.Mode} / {theme.Style}");
MacConfig.MinimizeEffectChanged += (effect, ms) => Console.WriteLine($"最小化效果：{effect} ({ms}ms)");
MacConfig.PerformanceModeChanged += mode => Console.WriteLine($"性能模式：{mode}");
MacConfig.FrameRatePolicyChanged += (mode, fps) => Console.WriteLine($"帧率策略：{mode} ({fps} FPS)");
```

### 2.1 Series 0.6 光学液态玻璃折射、次像素几何与动态 DPI 事件

自 Series 0.6 起，`MacConfig` 新增了 3 项实时渲染API外观配置属性与 1 个动态 DPI 广播事件，修改属性会自动触发所有已挂载窗口重绘：

| 成员 | 类型 / 签名 | 默认值 | 说明 |
| :--- | :--- | :---: | :--- |
| `LiquidGlassRefractionEnabled` | `bool` | `true` | 全局开关 Liquid Glass 的 `SKRuntimeEffect` / SkSL 光学边缘折射与色散高光；在 `PowerSaver` 模式或不支持 SkSL 的渲染环境中由 Skia 渲染API 自动静默降级 |
| `LiquidGlassRefractionStrength` | `float` | `0.35f` | 调节光学折射强度，自动钳制在 `[0f .. 1f]`；传入 `NaN` 或无穷大会被安全忽略，设为 `0f` 等效关闭 |
| `PreferredSubpixelGeometry` | `MacSubpixelGeometry` | `Auto` | 指定不透明表面文字抗锯齿的 LCD 次像素排列（`Auto` / `Unknown` / `RgbHorizontal` / `BgrHorizontal` / `RgbVertical` / `BgrVertical`）；`Auto` 自动读取 Win32 ClearType 或 Linux `Xft.rgba`，且透明窗口会自动强制使用 `Unknown` 灰度抗锯齿防止彩边 |
| `DpiScaleChanged` | `event Action<float, float>?` | — | 当窗口跨屏或系统缩放变更触发 `MacConfig.NotifyDpiScaleChanged(oldScale, newScale)` 时在 UI 线程广播 `(oldDpiScale, newDpiScale)`（自动过滤无效值与 `< 0.01` 抖动，并隔离单个订阅者异常）；`SkiaResourceCaches` 会自动订阅该事件同步刷新缩放相关缓存 |

```csharp
using MacUI.Sharp.Facades;

// 1. 开关并微调 Liquid Glass 光学边缘折射强度（范围 [0..1]，默认开启、0.35f）
MacConfig.LiquidGlassRefractionEnabled = true;
MacConfig.LiquidGlassRefractionStrength = 0.50f;

// 2. 适配特定面板（如 BGR 4K 屏或 OLED）的 LCD 次像素抗锯齿排列
//    大多数场景保持默认 Auto 即可自动匹配系统 ClearType / Xft.rgba
MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.BgrHorizontal;

// 3. 监听跨显示器或系统动态 DPI 缩放变更，同步清理业务侧按物理像素烘焙的自定义缓存
MacConfig.DpiScaleChanged += (oldScale, newScale) =>
{
    Console.WriteLine($"DPI 缩放变化：{oldScale:0.##}x -> {newScale:0.##}x");
    MyCustomBitmapCache.Clear();
};
```

关于 SkSL 光学折射自动降级策略、透明表面防彩边保护以及 `SkiaResourceCaches` DPI 缓存失效细节，请参见 [主题系统、Liquid Glass 材质与排版指南](./theming-and-liquid-glass.md)；关于三档性能模式、持久 GPU 保留层局部重绘与无上限帧率解锁的细节，请参见 [性能模式、帧率解锁与渲染优化](./performance-and-frame-rate.md)。

手动创建的 `MacWindowRoot` 窗口也可随时挂入自动同步（内部使用弱引用持有，同时返回 `IDisposable` 供关闭时主动解绑）：

```csharp
using IDisposable binding = MacConfig.AttachWindow(secondRoot, secondPlatformWindow);
```

需要恢复框架初始默认值时，调用 `MacConfig.ResetDefaults()` 即可（同时会重置 `LiquidGlassRefractionEnabled`、`LiquidGlassRefractionStrength` 与 `PreferredSubpixelGeometry`）。

---

## 3. 跨平台窗口提醒与动态尺寸约束：`MacWindowManager`

除管理次级窗口与模态窗口生命周期外，`MacWindowManager` 在 Series 0.7 中新增了 4 组统一的跨平台窗口辅助方法，将底层的 `IWindowAttentionCapability` 与 `IWindowSizeConstraintsCapability` 收拢为简洁且空值/无头安全的静态调用——**每组方法均同时提供 `MacWindowRoot?` 与 `IPlatformWindow?` 两个重载**：

| 方法 | 支持重载 | 返回值 | 说明与平台映射 |
| :--- | :--- | :---: | :--- |
| `FlashWindow(..., mode, count)` | `MacWindowRoot?` / `IPlatformWindow?` | `bool` | 触发或停止操作系统用户提醒闪烁（`MacWindowFlashMode`：`Stop` / `Caption` / `Tray` / `All` / `UntilForeground`，默认 `UntilForeground`、`count = 3`，负数自动钳制为 `0`）。Windows 调用 `FlashWindowEx`，Linux 映射至 `_NET_WM_STATE_DEMANDS_ATTENTION` |
| `SetTaskbarOverlayIcon(..., badgeIcon, description?)` | `MacWindowRoot?` / `IPlatformWindow?` | `bool` | 设置或清除任务栏状态叠加角标（`badgeIcon` 传 `null` 即清除，`description` 为可选无障碍说明）。Windows 调用 `ITaskbarList3::SetOverlayIcon`（自动封送至 UI 线程并在 Explorer 重启后自动恢复），Linux 端安全兼容不抛异常 |
| `SetMaxWindowSize(..., maxWidth, maxHeight)` | `MacWindowRoot?` / `IPlatformWindow?` | `bool` | 运行时动态更新窗口最大逻辑尺寸上限（DIP，`0` 或负数会被钳制为 `0` 表示解除该轴上限）。分别映射至 Win32 `WM_GETMINMAXINFO`、Linux X11 `PMaxSize` 与原生 Wayland `xdg_toplevel` 约束 |
| `GetMaxWindowSize(...)` | `MacWindowRoot?` / `IPlatformWindow?` | `(int MaxWidth, int MaxHeight)` | 读取当前动态最大逻辑尺寸上限（非负 DIP，`0` 表示不限制）；目标为 `null`、未绑定原生窗口或无头环境下安全返回 `(0, 0)` |

> **安全回退保证**：在离屏渲染、无头单元测试或尚未附加原生窗口时调用上述方法，均不会抛出异常——写操作安全返回 `false`，`GetMaxWindowSize` 安全返回 `(0, 0)`。通过 `MacWindowManager.Open(...)` 创建多窗口时，也会自动透传 `MacWindowOptions.MaxWidth` 与 `MaxHeight`。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

// --- 方式 A：直接传入 MacWindowRoot（日常页面与按钮回调中最便捷） ---
// 1. 闪烁任务栏提醒（直至窗口回到前台，或显式停止）
bool flashed = MacWindowManager.FlashWindow(root, MacWindowFlashMode.UntilForeground, count: 3);
MacWindowManager.FlashWindow(root, MacWindowFlashMode.Stop, count: 0);

// 2. 设置与清除任务栏叠加角标
MacImageSource badge = MacImageSource.CreateGradientBitmap(
    24, 24, MacColor.FromHex("#34C759"), MacColor.FromHex("#0D9488"), "badge-active");
bool badgeApplied = MacWindowManager.SetTaskbarOverlayIcon(root, badge, description: "同步运行中");
MacWindowManager.SetTaskbarOverlayIcon(root, null); // 传入 null 清除角标

// 3. 运行时动态限制与读取最大窗口逻辑尺寸（DIP，0 表示解除该轴上限）
bool constrained = MacWindowManager.SetMaxWindowSize(root, maxWidth: 1440, maxHeight: 960);
(int maxW, int maxH) = MacWindowManager.GetMaxWindowSize(root);
MacWindowManager.SetMaxWindowSize(root, 0, 0); // 解除限制

// --- 方式 B：直接传入底层 IPlatformWindow（如 ConfigureWindow 或 MacManagedWindow.Window） ---
IPlatformWindow? platformWindow = MacWindowManager.ActiveWindow?.Window;
MacWindowManager.FlashWindow(platformWindow, MacWindowFlashMode.Tray, count: 2);
MacWindowManager.SetTaskbarOverlayIcon(platformWindow, badge, description: "构建进行中");
MacWindowManager.SetMaxWindowSize(platformWindow, 1600, 1000);
(int winMaxW, int winMaxH) = MacWindowManager.GetMaxWindowSize(platformWindow);
```

---

## 4. 一行反馈：`MacMessage`、`MacNotification`、`MacModal`、`MacDrawerHost`

通过 `MacDesktopApp.Create()` / `MacApp.Create()` 构建的窗口会自动装配 `MacFeedbackHost`（内置 `MacDrawer`、`MacNotificationCenter`、`MacToastManager`）并注册到 `MacUIContext`。在 `V0.5-RC3` 及以上版本中，全局反馈层统一渲染于 `MacWindowRoot` 最顶层，不会被模态遮罩或滚动内容遮挡；若窗口尚未注册时误调这些方法，它们不会抛异常，而是安全返回 `false`。

### 4.1 顶部轻提示：`MacMessage`

```csharp
MacMessage.Success("设置已保存");
MacMessage.Info("正在后台同步…", durationSeconds: 2.5);
MacMessage.Warning("网络连接不稳定");
MacMessage.Error("导出失败，请检查文件权限");

// 清除当前全部 Toast
MacMessage.Clear();
```

### 4.2 右上角通知卡片：`MacNotification`

通知卡片会自动读取当前窗口标题作为应用名，并按当前语言展示本地化时间戳（中文显示“刚刚”，英文显示“now”）：

```csharp
MacNotification.Success(
    title: "导出完成",
    message: "report-2026.pdf 已保存到文档目录。",
    durationSeconds: 5.0,
    actionText: "打开目录",
    onAction: () => Console.WriteLine("打开文件所在位置"));

MacNotification.Warning("发现新版本", "MacUI.Sharp 0.7.0-rc.4 已发布。");
MacNotification.Error("同步中断", "远程服务器返回 503，稍后将自动重试。");
```

### 4.3 模态对话框与顶部 Sheet：`MacModal`

内置按钮文字（好 / 取消 / 删除 / 完成）会自动跟随 `MacLocalization.Current` 切换，也支持按需覆写：

```csharp
// 普通信息 / 警告弹窗
MacModal.Info("提示", "操作已执行完成。");
MacModal.Warning("注意", "当前配置尚未保存。");

// 确认对话框
MacModal.Confirm(
    title: "确认发布？",
    message: "发布后当前草稿将对团队所有成员可见。",
    onConfirm: () => MacMessage.Success("已发布"),
    onCancel: () => MacMessage.Info("已取消"));

// 危险操作确认框（红色 Destructive 按钮）
MacModal.Destructive(
    title: "删除项目",
    message: "删除后无法从废纸篓恢复，请确认。",
    onConfirm: () => MacMessage.Warning("项目已删除"),
    destructiveText: "彻底删除");

// 顶部下拉 Sheet 面板（自带底部操作栏）
var formPanel = new MacStackPanel(MacOrientation.Vertical, 10f)
    .AddRange(
        new MacLabel("新文件夹名称"),
        new MacTextField("未命名文件夹"));

MacModal.ShowSheet(
    title: "新建文件夹",
    content: formPanel,
    subtitle: "将创建在当前工作区根目录",
    onConfirm: () => MacMessage.Success("文件夹已创建"));
```

### 4.4 滑出抽屉：`MacDrawerHost`

```csharp
var inspector = new MacStackPanel(MacOrientation.Vertical, 12f)
    .AddRange(
        new MacLabel("节点属性"),
        new MacSwitch(true, "启用阴影"),
        new MacSwitch(true, "启用毛玻璃"));

MacDrawerHost.Open(
    title: "属性检查器",
    content: inspector,
    subtitle: "右侧滑出面板",
    placement: MacDrawerPlacement.Right,
    size: 360f);

// 代码关闭抽屉（用户也可按 Esc 或点击遮罩关闭）
MacDrawerHost.Close();
```

### 手动接入 `MacUIContext`

如果你自行组装 `MacWindowRoot` 而未使用 `MacDesktopApp` / `MacApp`，可通过 `MacUIContext.Register(...)` 启用上述全部静态入口：

```csharp
var feedbackHost = new MacFeedbackHost(myMainContent);
root.Content = feedbackHost;

using IDisposable contextScope = MacUIContext.Register(
    root,
    toastManager: feedbackHost.ToastManager,
    notificationCenter: feedbackHost.NotificationCenter,
    drawer: feedbackHost.Drawer);
```

---

## 5. 异步多线程防卡顿、防抖与节流：`MacDispatcher`

`Win32PlatformHost.Run` 与 `LinuxPlatformHost.Run` 启动期间会自动安装 **`MacUiSynchronizationContext`** 并绑定 `MacDispatcher`：

- **原生 `async` / `await` 自动回切 UI 线程**：在事件回调中 `await Task.Run(...)` 或等待网络/磁盘 IO 后，后续代码自动恢复到 UI 线程，可直接安全操作控件。
- **一键后台卸载（`RunBackgroundAsync`）**：把耗时同步任务卸载到线程池，完成后自动将结果或异常切回 UI 线程。
- **线程校验与无头兼容**：提供 `MacDispatcher.CheckAccess()`、`MacDispatcher.VerifyAccess()` 与 `MacDispatcher.UiThreadId`；在无头测试模式下自动内联执行。

### 5.1 异步卸载与 UI 调度

```csharp
using System.Threading.Tasks;
using MacUI.Sharp.Facades;

// 方式 1：直接在事件中使用 async/await（自动回切 UI 线程）
loadButton.Clicked += async () =>
{
    loadButton.IsEnabled = false;
    try
    {
        string result = await Task.Run(() => HeavySyncQuery());
        statusLabel.Text = result; // 已安全回到 UI 线程
        MacMessage.Success("加载完成");
    }
    finally
    {
        loadButton.IsEnabled = true;
    }
};

// 方式 2：使用 MacDispatcher.RunBackgroundAsync 一行卸载耗时任务
await MacDispatcher.RunBackgroundAsync(
    work: () => LoadDataFromDisk(),
    onUiCompleted: data =>
    {
        statusLabel.Text = data;
        MacMessage.Success("加载完成");
    },
    onUiError: ex => MacMessage.Error($"加载失败：{ex.Message}"));

// 方式 3：后台线程手动投递或异步等待 UI 线程返回结果
MacDispatcher.Post(() => statusLabel.Text = "后台推送更新");
string title = await MacDispatcher.InvokeAsync(() => root.TitleBar.Title);
await MacDispatcher.InvokeTaskAsync(async () =>
{
    await Task.Delay(100);
    statusLabel.Text = "异步 UI 操作完成";
});
```

### 5.2 输入防抖（`Debounce`）与高频节流（`Throttle`）

```csharp
// 搜索框防抖：连续输入期间重置计时器，仅把最后一次关键字派发到 UI 线程
searchField.TextChanged += keyword =>
{
    MacDispatcher.Debounce("global-search", delayMs: 250, () =>
    {
        RunSearch(keyword);
    });
};

// 提前取消挂起的防抖回调
MacDispatcher.CancelDebounce("global-search");

// 高频节流：限制滚动预览、拖拽重算等触发频率
bool executed = MacDispatcher.Throttle("preview-refresh", intervalMs: 100, () =>
{
    RefreshPreview();
});
```

---

## 6. 强类型消息总线：`MacEventHub`

当侧边栏、工具栏与深层子页面需要解耦通信时，可以用 `MacEventHub` 发送强类型消息（推荐用 `record` 或 `readonly record struct` 定义消息体）：

```csharp
using MacUI.Sharp.Facades;

public sealed record ProjectOpenedMessage(string ProjectPath);

// 订阅消息，保留 IDisposable（也可直接交给 MacBindingScope 自动释放）
using IDisposable sub = MacEventHub.Subscribe<ProjectOpenedMessage>(msg =>
{
    MacMessage.Info($"已打开项目：{msg.ProjectPath}");
});

// 仅接收一次的订阅（触发前自动退订，重入发布也不会重复执行）
MacEventHub.SubscribeOnce<ProjectOpenedMessage>(msg =>
{
    Console.WriteLine($"首次打开：{msg.ProjectPath}");
});

// 发布消息
MacEventHub.Publish(new ProjectOpenedMessage(@"D:\Work\DemoApp"));
```

`MacEventHub.Publish<TMessage>` 在触发回调前会拍下订阅者快照并检查取消标记，因此在回调内部安全增删订阅都不会触发集合修改异常。

---

## 7. 拖拽与富格式剪贴板：`MacDragDrop.DoDragDrop`、`IRichClipboard` 与 `MacDataObject`

### 7.1 统一多格式载荷：`MacDataObject`

`MacDataObject` 是应用内拖拽、跨进程 OS 拖拽和富格式剪贴板共用的数据容器，内置 `Text`、`Html`、`Rtf`、`Image`（`MacImageSource`）与 `Files` 快捷属性，同时支持按自定义 MIME 类型存取任意强类型对象：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

var payload = new MacDataObject
{
    Text = "季度汇报.pdf",
    Html = "<strong>季度汇报.pdf</strong>",
    Files = new[] { @"D:\Docs\Q4-Report.pdf" }
};
payload.SetData("application/x-myapp-card-id", 42);

// 读取自定义格式载荷
int cardId = payload.GetData<int>("application/x-myapp-card-id");
```

### 7.2 应用内与 OS 双向拖拽：`MacDragDrop.DoDragDrop`

通过 **`MacDragDrop`** 静态入口可以发起两类拖拽：
- **应用内拖拽**（`useOsDrag: false`，默认）：由 `MacWindowRoot.DragDropManager` 驱动，自动渲染液态玻璃风格的悬浮预览胶囊，并实时命中设置了 `AllowDrop = true` 的目标控件。
- **跨进程 OS 拖出**（`useOsDrag: true`）：委托给底层窗口的 `IOsDragDropCapability.StartOsDrag(...)`（Windows 走 NativeAOT 兼容的 OLE `DoDragDrop`，Linux 走 X11 `Xdnd`），可直接把文本或文件拖到外部应用或桌面文件夹。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;

// 1. 直接触发拖拽（例如在自定义卡片的拖拽手柄或指针事件里调用）
var data = MacDataObject.FromText("任务 #1024：优化渲染API");
data.SetData("application/x-task-id", 1024);

// 应用内拖拽
MacDragDropEffects inAppResult = MacDragDrop.DoDragDrop(
    source: dragHandle,
    data: data,
    allowedEffects: MacDragDropEffects.Copy | MacDragDropEffects.Move,
    previewLabel: "任务 #1024");

// 跨进程拖出到外部应用（Win32 OLE / Linux Xdnd）
MacDragDropEffects osResult = MacDragDrop.DoDragDrop(
    source: exportChip,
    data: MacDataObject.FromFiles(new[] { @"D:\Exports\report.png" }),
    allowedEffects: MacDragDropEffects.Copy,
    previewLabel: "report.png",
    useOsDrag: true);
```

如果希望避免轻点控件时误触拖拽，可在自定义元素的 `OnPointerPressed` 中使用 **`MacDragDrop.BeginPendingDrag`**，只有指针移动超过阈值（默认 `5f` DIP）后才真正生成载荷并启动拖拽：

```csharp
public sealed class DraggableTaskCard : MacCard
{
    private readonly string _taskTitle;

    public DraggableTaskCard(string taskTitle) : base(taskTitle)
    {
        _taskTitle = taskTitle;
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        base.OnPointerPressed(e);
        MacDragDrop.BeginPendingDrag(
            source: this,
            startPosition: e.Position,
            dataFactory: () => MacDataObject.FromText(_taskTitle),
            allowedEffects: MacDragDropEffects.Copy | MacDragDropEffects.Move,
            previewLabel: _taskTitle,
            thresholdDip: 5f);
    }
}

public sealed class TaskDropZone : MacCard
{
    public TaskDropZone() : base("投放区", "将任务卡片或外部文件拖到这里")
    {
        AllowDrop = true;
    }

    public override void OnDragOver(MacDragEventArgs e)
    {
        if (e.Data.ContainsFormat(MacDataFormats.Text) || e.Data.Files is { Count: > 0 })
        {
            e.Effects = e.AllowedEffects.HasFlag(MacDragDropEffects.Move)
                ? MacDragDropEffects.Move
                : MacDragDropEffects.Copy;
            e.Handled = true;
        }
    }

    public override void OnDrop(MacDragEventArgs e)
    {
        if (e.Data.Files is { Count: > 0 } files)
        {
            MacMessage.Success($"已接收 {files.Count} 个文件：{files[0]}");
            e.Handled = true;
        }
        else if (!string.IsNullOrEmpty(e.Data.Text))
        {
            MacMessage.Info($"已放入任务：{e.Data.Text}");
            e.Handled = true;
        }
    }
}
```

### 7.3 富格式剪贴板：`IRichClipboard`

`Win32Clipboard`、`X11Clipboard` 与无头测试默认使用的 `InMemoryClipboard` 均实现了 **`IRichClipboard`**（继承自 `IMacClipboard`）。通过 `root.Clipboard is IRichClipboard rich` 即可读写多格式载荷、HTML、图像或文件列表：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

if (root.Clipboard is IRichClipboard rich)
{
    // 1. 一次写入多格式载荷（支持同时提供 HTML、纯文本与图片）
    var data = new MacDataObject
    {
        Text = "MacUI.Sharp V0.7-RC4 摘要",
        Html = "<h3>MacUI.Sharp V0.7-RC4</h3><p>支持富格式剪贴板与跨平台拖拽。</p>",
        Image = MacImageSource.FromFile("assets/preview.png")
    };
    rich.SetDataObject(data);

    // 2. 也可直接调用单项快捷方法
    rich.SetFiles(new[] { @"D:\Work\Q4-Report.pdf" });

    // 3. 读取并检查当前剪贴板内容
    if (rich.ContainsHtml())
    {
        string? html = rich.GetHtml();
        MacMessage.Info($"剪贴板含 HTML（{html?.Length ?? 0} 字符）");
    }
    else if (rich.ContainsImage() && rich.GetImage() is { } image)
    {
        MacMessage.Info($"剪贴板含图片（{image.PixelWidth}×{image.PixelHeight}）");
    }
    else if (rich.ContainsFiles() && rich.GetFiles() is { Count: > 0 } files)
    {
        MacMessage.Info($"剪贴板含 {files.Count} 个文件，首个为：{files[0]}");
    }
}
```

---

## 8. 多显示器查询与定位：`MacScreen.AllScreens` 与 `MacScreen.FromWindow`

在多屏办公和混合 DPI 场景下，**`MacScreen`** 提供了统一的跨平台显示器拓扑查询能力（Windows 通过 Win32 Display/Monitor API，Linux 通过 X11 RandR / Screen Provider；无头或单元测试环境下安全返回 `1920×1080` 的默认主屏对象，不抛异常）：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

// 1. 枚举当前连接的所有物理显示器
IReadOnlyList<MacScreenInfo> screens = MacScreen.AllScreens;
foreach (MacScreenInfo screen in screens)
{
    string tag = screen.IsPrimary ? " [主屏]" : string.Empty;
    Console.WriteLine(
        $"{screen.DeviceName}{tag}: " +
        $"物理 {screen.Bounds.Width:0}×{screen.Bounds.Height:0}, " +
        $"逻辑 {screen.LogicalSize.Width:0}×{screen.LogicalSize.Height:0}, " +
        $"DPI {screen.DpiScale * 100f:0}%, 刷新率 {screen.RefreshRateHz} Hz");
}

// 2. 查询当前窗口所在的显示器，并将子窗口居中摆放到同一屏幕的可用工作区
MacScreenInfo current = MacScreen.FromWindow(root.AttachedWindow);
MacRect work = current.WorkingArea;
float dialogWidth = 480f;
float dialogHeight = 320f;
float logicalWorkW = work.Width / current.DpiScale;
float logicalWorkH = work.Height / current.DpiScale;

var centeredPos = new MacPoint(
    (work.X / current.DpiScale) + (logicalWorkW - dialogWidth) * 0.5f,
    (work.Y / current.DpiScale) + (logicalWorkH - dialogHeight) * 0.5f);

MacMessage.Info($"当前屏幕：{current.DeviceName}（{current.DpiScale * 100f:0}% · {current.RefreshRateHz}Hz），居中坐标：({centeredPos.X:0}, {centeredPos.Y:0})");
```

除 `MacScreen.AllScreens` 与 `MacScreen.FromWindow(IPlatformWindow?)` 外，还可以用 `MacScreen.PrimaryScreen` 获取主显示器，或用 `MacScreen.FromPoint(MacPoint)` 根据屏幕坐标反查所在显示器。

---

## 9. MVVM 生命周期与异步命令：`MacBindingScope` 与 `MacAsyncRelayCommand`

### 9.1 自动随视觉树释放绑定：`MacBindingScope`

使用 `BindText`、`BindIsOn`、`BindValue` 或 `MacEventHub.Subscribe` 会返回 `IDisposable` 订阅句柄。与其在每个页面手工维护 `List<IDisposable>`，不如直接用 **`MacBindingScope`** 与 **`.DisposeWith(...)`** 把订阅生命周期绑定到页面容器上——容器从视觉树卸载（触发 `DetachedFromVisualTree`）时，所有订阅会自动逆序释放，彻底杜绝内存泄漏。

此外，自 `V0.5-RC3` 起，通过 `MacBindableObject` / `SubscribeProperty` 建立的绑定在非 UI 线程触发 `PropertyChanged` 时会自动调度回 UI 线程，无需业务层手写 `MacDispatcher.Post`。

```csharp
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;

public sealed class WorkspaceViewModel : MacBindableObject
{
    private string _title = "季度报表";
    private bool _autoSave = true;

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public bool AutoSave
    {
        get => _autoSave;
        set => SetProperty(ref _autoSave, value);
    }
}

MacElement BuildWorkspacePanel(WorkspaceViewModel vm)
{
    var panel = new MacStackPanel(MacOrientation.Vertical, 12f);
    var titleInput = new MacTextField("输入文档标题");
    var previewLabel = new MacLabel();
    var autoSaveSwitch = new MacSwitch(false, "自动保存");

    // 方式 A：直接通过 .DisposeWith(panel) 挂载到容器视觉树生命周期
    // panel 被移除或页面切换时，以下全部订阅自动释放
    titleInput
        .BindText(vm, nameof(vm.Title), m => m.Title, (m, v) => m.Title = v)
        .DisposeWith(panel);

    previewLabel
        .BindText(vm, nameof(vm.Title), m => $"当前文档：{m.Title}")
        .DisposeWith(panel);

    autoSaveSwitch
        .BindIsOn(vm, nameof(vm.AutoSave), m => m.AutoSave, (m, v) => m.AutoSave = v)
        .DisposeWith(panel);

    MacEventHub.Subscribe<ProjectOpenedMessage>(msg => vm.Title = msg.ProjectPath)
        .DisposeWith(panel);

    return panel.AddRange(titleInput, previewLabel, autoSaveSwitch);
}
```

> **提示**：如果某个控件会被临时从一个容器摘除再挪到另一个容器（Reparenting），可通过 `MacBindingScope.AttachTo(element, disposeOnDetach: false)` 或 `.DisposeWith(element, disposeOnDetach: false)` 保留订阅，待彻底销毁时再手动调用 `scope.Dispose()`。

### 9.2 防重入、可取消的异步命令：`MacAsyncRelayCommand`

所有交互按钮（如 `MacPushButton`、`MacIconButton` 等）均直接支持 `Command` 属性，并以弱监听自动同步 `IsEnabled` 状态。搭配 **`MacAsyncRelayCommand`**（或泛型版 `MacAsyncRelayCommand<T>`）可以一步解决异步请求中最容易踩的两个坑：**按钮双击重入**与**中途取消/异常兜底**：

```csharp
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;

var statusLabel = new MacLabel("就绪");
var cancelBtn = new MacPushButton("取消同步", MacButtonVariant.Secondary) { IsEnabled = false };

var syncCommand = new MacAsyncRelayCommand(
    execute: async (CancellationToken ct) =>
    {
        statusLabel.Text = "正在同步远程配置…";
        await Task.Delay(1500, ct);
        statusLabel.Text = "同步完成";
        MacMessage.Success("配置已同步到云端");
    },
    canExecute: () => true,
    allowConcurrentExecutions: false, // 默认 false：执行期间自动禁用绑定按钮防止重复点击
    onException: ex =>
    {
        statusLabel.Text = "同步失败";
        MacMessage.Error($"同步异常：{ex.Message}");
    });

syncCommand.IsRunningChanged += running =>
{
    cancelBtn.IsEnabled = running && syncCommand.CanBeCanceled;
};

var syncBtn = new MacPushButton("立即同步", MacButtonVariant.Primary)
{
    Icon = MacIconGlyph.Sync,
    Command = syncCommand // 绑定后按钮自动随 IsRunning / CanExecute 启用或禁用
};

cancelBtn.Clicked += () =>
{
    syncCommand.Cancel();
    statusLabel.Text = "已取消同步";
};

var toolbar = new MacStackPanel(MacOrientation.Horizontal, 10f)
    .AddRange(syncBtn, cancelBtn, statusLabel);
```

---

## 10. 声明式表单与异步校验：`MacForm` 与 `MacFormField`

**`MacForm`** 与 **`MacFormField`** 把字段标题、必填红星 `*`、辅助说明、内联错误提示条、同步与异步校验、脏状态追踪（`IsDirty`）、提交按钮联动禁用以及校验失败后**自动滚动并聚焦首个错误字段**全部整合在一起：

```csharp
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;

var userNameInput = new MacTextField("例如：alex_dev");
var emailInput = new MacTextField("name@company.com");
var submitBtn = new MacPushButton("创建账号", MacButtonVariant.Primary)
{
    Icon = MacIconGlyph.CheckCircle
};

// 1. 独立构造 MacFormField，可自定义必填错误提示与下方辅助说明
var userNameField = new MacFormField(
    label: "用户名",
    input: userNameInput,
    isRequired: true,
    validator: () => MacValidationRules.MinLength(userNameInput.Text?.Trim(), 3)
        ? MacValidationResult.Success
        : MacValidationResult.Error("用户名至少需要 3 个字符"),
    hint: "仅支持字母、数字与下划线")
{
    RequiredErrorMessage = "请先填写用户名"
};

// 2. 组装 MacForm，同时接入同步规则与异步查重校验
var form = new MacForm(spacing: 12f)
{
    ValidateOnChange = true,
    DisableSubmitWhenInvalid = true
}
    .AddField(userNameField)
    .AddAsyncField(
        label: "工作邮箱",
        input: emailInput,
        validator: () => MacValidationRules.Email(emailInput.Text?.Trim())
            ? MacValidationResult.Success
            : MacValidationResult.Error("请输入合法的邮箱地址"),
        asyncValidator: async (CancellationToken ct) =>
        {
            await Task.Delay(300, ct); // 模拟异步查重接口
            bool taken = string.Equals(
                emailInput.Text?.Trim(),
                "admin@company.com",
                StringComparison.OrdinalIgnoreCase);

            return taken
                ? MacValidationResult.Error("该邮箱已被占用，请更换其他邮箱")
                : MacValidationResult.Success;
        },
        required: true,
        hint: "提交时将联网校验邮箱是否可用")
    .BindSubmitButton(submitBtn);

form.Submitted += () =>
{
    MacMessage.Success($"账号已创建：{userNameInput.Text}");
    form.ResetDirty();
};
```

关键行为说明：
- 绑定 `BindSubmitButton(submitBtn)` 后，只要存在异步校验器，点击提交按钮会自动执行 `TrySubmitAsync` 并在请求期间禁用提交按钮防止重入；纯同步表单则执行 `TrySubmit()`。
- 当任一字段校验失败时，`MacForm` 会自动将外层 `MacScrollViewer` 滚至首个无效字段并将键盘焦点定位到该输入框。
- 如需配合 ViewModel 的 `INotifyDataErrorInfo`（`MacBindableValidationObject`），可直接结合 `MacDataErrorInfoBinder` 与 `MacFormField` 联动显示错误状态。

---

## 11. 342 个内置矢量图标目录：`MacIconCatalog`

MacUI.Sharp 内置 **342 个**苹果风格矢量图标（`MacIconGlyph`），全部基于纯矢量路径绘制，在 100%–250% 高分屏下始终保持锐利边缘并自动适配浅色/深色主题色。

**`MacIconCatalog`** 为这 342 个图标提供了零反射、NativeAOT 安全的元数据查询、分类浏览、多关键字搜索与字符串解析能力：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

// 1. 查询内置图标总数（342 个）
int totalCount = MacIconCatalog.All.Count;

// 2. 按功能分类浏览（共 11 个 MacIconCategory：General / Navigation / Files / Editing / Media /
//    Communication / Developer / Security / TimeAndWeather / DataAndLayout / DevicesAndCommerce）
IReadOnlyList<MacIconMetadata> devIcons = MacIconCatalog.GetByCategory(MacIconCategory.Developer);

// 3. 多词不区分大小写关键词搜索（支持限定分类）
IReadOnlyList<MacIconMetadata> searchResults = MacIconCatalog.Search("git");
IReadOnlyList<MacIconMetadata> securityLocks = MacIconCatalog.Search("lock", MacIconCategory.Security);

// 4. 从配置或 JSON 字符串零反射解析图标（AOT 友好，替代 Enum.TryParse）
if (!MacIconCatalog.TryParse("Rocket", out MacIconGlyph deployGlyph))
    deployGlyph = MacIconGlyph.Sparkles;

// 5. 获取单个图标的完整元数据（名称、分类、同义关键词、是否实心变体）
MacIconMetadata? meta = MacIconCatalog.GetMetadata(deployGlyph);
Console.WriteLine($"{meta?.Name} [{meta?.Category}] Keywords: {string.Join(", ", meta?.Keywords ?? Array.Empty<string>())}");

// 6. 直接应用到按钮、侧边栏或图标按钮
var deployBtn = new MacPushButton($"部署（共 {totalCount} 图标可选）", MacButtonVariant.Primary)
{
    Icon = deployGlyph
};

var iconToolbar = new MacStackPanel(MacOrientation.Horizontal, 6f);
foreach (MacIconMetadata item in searchResults)
{
    iconToolbar.Add(new MacIconButton(item.Glyph, tooltipText: item.Name));
}
```

---

## 12. 全系列控件流式构建扩展：`MacFluentExtensions`

在 `V0.9-RC2` 中，**`MacFluentExtensions`**（命名空间 `MacUI.Sharp.Core`）全面扩展，覆盖通用元素元数据与交互、布局坐标与网格定位，以及 Series 0.6–0.9 全部常用控件与 `MacWindowRoot`。所有扩展方法均返回调用方自身类型，全程**零反射、NativeAOT 与 IL 裁剪友好**。

### 12.1 通用元数据、提示、样式表、路由事件与和弦快捷键

使用 `WithAutomationId`、`WithTooltip`、`WithClass`、`WithStyleSheet`、`WithEventHandler`、`WithKeyBinding` 与 `WithKeyChord`，可在构造控件树时以一条流畅表达式完成无障碍标识、悬停提示、样式类与键鼠交互装配：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Theme;

// 定义作用域样式表（零反射、自动作用于子树）
var toolbarSheet = new MacStyleSheet()
    .Add(MacStyle.ForClass("toolbar-cta").Set<MacPushButton>(b => b.Variant = MacButtonVariant.Primary));

var saveBtn = new MacPushButton("保存")
    .WithAutomationId("toolbar.save")
    .WithTooltip("保存当前文档", shortcut: "Ctrl+S", placement: MacTooltipPlacement.Bottom)
    .WithClass("toolbar-cta", "compact");

var workspacePanel = new MacStackPanel(MacOrientation.Vertical, 12f)
    .WithStyleSheet(toolbarSheet)
    .WithEventHandler(MacRoutedEvents.KeyDown, (sender, e) =>
    {
        if (e.Key == MacKey.Escape)
        {
            MacMessage.Info("已退出当前编辑状态");
            e.Handled = true;
        }
    })
    .WithKeyBinding(
        new MacKeyGesture(MacKey.S, MacKeyModifiers.Control),
        () => MacMessage.Success("已保存（Ctrl+S）"))
    .WithKeyChord(
        MacKeyChord.Parse("Ctrl+K, Ctrl+C"),
        () => MacMessage.Info("已触发两步和弦：注释选中行（Ctrl+K, Ctrl+C）"))
    .AddRange(saveBtn);
```

### 12.2 布局坐标、层级与网格单元格定位

对于 `MacCanvas` 绝对定位与 `MacGrid` 网格排布，可以直接使用 `AtPosition` / `WithZIndex`（以及 `AtLeft` / `AtTop` / `AtRight` / `AtBottom`）与 `InGridCell`：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;

// 1. MacCanvas：用 AtPosition 与 WithZIndex 链式声明坐标和叠放层级
var overlayCanvas = new MacCanvas()
    .WithSize(420f, 180f)
    .Add(new MacCard("底图卡片")
        .WithSize(280f, 120f)
        .AtPosition(16f, 20f)
        .WithZIndex(1))
    .Add(new MacBadge("LIVE")
        .AtPosition(256f, 12f)
        .WithZIndex(10));

// 2. MacGrid：用 InGridCell 声明行列与跨度（在挂入视觉树前调用也会自动延迟生效）
var layoutGrid = new MacGrid { ColumnSpacing = 12f, RowSpacing = 10f }
    .AddColumn(MacGridLength.Pixels(160f))
    .AddColumn(MacGridLength.Star(1f))
    .AddRow(MacGridLength.Auto)
    .AddRow(MacGridLength.Star(1f));

var headerLabel = new MacLabel("仪表盘概览").InGridCell(row: 0, column: 0, columnSpan: 2);
var navCard = new MacCard("导航").InGridCell(row: 1, column: 0);
var bodyCard = new MacCard("主工作区").InGridCell(row: 1, column: 1);

layoutGrid.Add(headerLabel);
layoutGrid.Add(navCard);
layoutGrid.Add(bodyCard);
```

### 12.3 控件专属流式配置与 `MacWindowRoot` 扩展

涵盖日期时间格式、密码显隐与清除按钮、图表缩放平移，以及窗口根的自定义 OKLCH 主题与内置 `F12` 开发者工具：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. MacDateTimePicker：自定义日期时间格式、24 小时制与秒级步进
var schedulePicker = new MacDateTimePicker(DateTime.Now)
    .WithDateTimeFormat("yyyy-MM-dd HH:mm:ss", use24Hour: true, showSeconds: true)
    .WithClearable(true);

// 2. MacTextField：密码可见性切换（失焦自动重新掩码）+ 尾部一键清除按钮
var tokenInput = new MacTextField("请输入 API Token") { IsPassword = true }
    .WithPasswordReveal(show: true, hideOnBlur: true)
    .WithClearButton(true)
    .WithMaxLength(128);

// 3. MacChart：开启滚轮缩放与水平拖拽平移
var telemetryChart = new MacChart("请求吞吐量", "支持滚轮缩放与拖拽平移", MacChartType.Line)
    .WithZoomAndPan(true)
    .WithSecondaryYAxis(show: true, title: "P95 (ms)");

// 4. MacWindowRoot：流式应用 OKLCH 品牌自定义主题并挂载 F12 DevTools
var root = new MacWindowRoot()
    .WithCustomTheme(MacColor.FromHex("#14B8A6"), MacThemeMode.Dark, MacVisualStyle.LiquidGlass)
    .WithDevTools(MacKey.F12, opt => opt.ShowPerformanceHud = true);
```

> 除上述高频方法外，`MacFluentExtensions` 还为 `MacGridSplitter`、`MacRichTextBlock`、`MacDrawingSurface`、`MacWebView`、`MacTabStrip`、`MacCollectionView`、`MacDataGrid`、`MacCodeEditor`、`MacTextArea` 与 `MacForm` 提供了完整的强类型链式扩展。

---

## 13. 运行时诊断横幅与元数据：`MacFrameworkInfo`

**`MacFrameworkInfo`**（命名空间 `MacUI.Sharp.Diagnostics`）为日志初始化、崩溃报告、“关于”对话框与内置诊断面板提供 NativeAOT / 裁剪安全的只读框架元数据，并通过 **`MacFrameworkInfo.FormatDiagnosticBanner()`** 一键输出标准单行环境横幅：

```csharp
using System;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Layout;

// 1. 启动阶段写入控制台或日志文件
// 输出示例：MacUI.Sharp 0.9.0-rc.2 | Windows (Win32) | .NET 10.0.0 | Liquid Glass / Classic Sequoia | SkiaSharp (ANGLE D3D11 / WGL / EGL / GLX / Software)
string banner = MacFrameworkInfo.FormatDiagnosticBanner();
Console.WriteLine(banner);

// 2. 在“关于”卡片中直接展示规范版本、目标框架矩阵与完整诊断横幅
var aboutCard = new MacCard($"{MacFrameworkInfo.Name} {MacFrameworkInfo.Version}", "运行时诊断信息")
{
    Content = new MacStackPanel(MacOrientation.Vertical, 6f)
        .AddRange(
            new MacLabel(banner),
            new MacLabel($"支持 TFM：{string.Join(", ", MacFrameworkInfo.SupportedTargetFrameworks)}"),
            new MacLabel($"官方包数：{MacFrameworkInfo.OfficialPackages.Count} 个（{string.Join(" / ", MacFrameworkInfo.SupportedPlatforms)}）"))
}.WithMargin(16f);
```

---

## 14. 更多桌面原生能力与排错延伸

- **API 稳定性承诺、7 包矩阵与打包规范**：参见 [API 稳定性与打包规范](../development/api-stability-and-packaging.md)（覆盖 SemVer 2.0 承诺、`EnablePackageValidation`、XML 文档与 5-TFM 支持矩阵）。
- **无头自动化测试与内置 F12 DevTools**：参见 [无头自动化测试与内置 F12 开发者工具](./headless-and-devtools.md)。
- **原生文件框、多窗口、快捷键、原生子控件与脚手架模板**：参见 [桌面平台能力、NativeAOT 与项目脚手架](./v02-platform-and-dx.md)（覆盖 `MacFileDialog`、`MacWindowManager`、`MacHotkeyManager`、`MacNativeControlHost` 与 `dotnet new macui-app / macui-mvvm`）。
- **光学液态玻璃折射、次像素几何与富文本排版**：参见 [主题系统、Liquid Glass 材质与排版指南](./theming-and-liquid-glass.md)。
- **性能模式与帧率解锁**：参见 [性能模式、帧率解锁与渲染优化](./performance-and-frame-rate.md)。
- **NativeAOT / `.NET 4.8` / Win32 与 Linux 排错**：参见 [常见问题与排错手册](../help/faq-and-troubleshooting.md)。
