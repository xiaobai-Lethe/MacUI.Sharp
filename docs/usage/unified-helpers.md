# 统一快捷封装指南（`MacUI.Sharp.Facades`）

在写日常桌面应用时，很多代码其实是重复的样板：创建平台宿主、配置窗口参数、绑定主题切换、手动往窗口里挂 Toast / 通知中心 / 抽屉层、从后台线程切回 UI 线程、给输入框做防抖，或者在不同页面之间传递消息。

`MacUI.Sharp.Facades` 借鉴了 **AntdUI**（`Config` / `Message` / `Notification` / `Modal` / `Drawer` / `EventHub`）和 **Avalonia**（`AppBuilder` / `Dispatcher`）的写法，把这些高频操作收拢成了一组静态入口和链式构造器：

| 入口类型 | 解决什么问题 | 典型写法 |
| :--- | :--- | :--- |
| `MacApp` / `MacAppBuilder` | 用链式代码配置并启动跨平台窗口，自动挂载浮层 | `MacApp.Create().UseTitle(...).UseContent(...).Run()` |
| `MacConfig` | 全局管理明暗主题、经典/液态玻璃风格、强调色、语言和最小化效果，并自动同步给所有窗口 | `MacConfig.SetDarkMode(true)`、`MacConfig.ToggleLanguage()` |
| `MacMessage` | 一行弹出顶部居中轻提示胶囊（Toast） | `MacMessage.Success("保存成功")` |
| `MacNotification` | 一行弹出右上角通知卡片，支持操作按钮 | `MacNotification.Info("构建完成", "全部测试已通过")` |
| `MacModal` | 一行弹出提示框、确认框、危险操作确认框或顶部 Sheet | `MacModal.Confirm("确认退出？", ...)` |
| `MacDrawerHost` | 一行从窗口任意边缘滑出抽屉面板 | `MacDrawerHost.Open("属性", panel)` |
| `MacDispatcher` | 后台线程切回 UI 线程，以及自带防抖（Debounce）与节流（Throttle） | `MacDispatcher.Debounce("search", 250, ...)` |
| `MacEventHub` | 轻量级强类型事件总线，用于页面与组件间解耦通信 | `MacEventHub.Publish(new UserLoggedIn(...))` |
| `MacFileDialog` | 跨平台系统原生打开文件、保存文件与选择文件夹对话框（V0.2） | `MacFileDialog.OpenFile("选择文件")` |
| `MacWindowManager` | 多窗口与模态子窗口管理，焦点切换自动联动 `MacUIContext`（V0.2） | `MacWindowManager.Open(options, root => ...)` |
| `MacHotkeyManager` | 窗口级快捷键注册、按 ID 替换与 `IDisposable` 注销（V0.2） | `root.Hotkeys.Register(MacKey.D, ..., () => ...)` |
| `MacBindableObject` | 零样板 MVVM 基类与一行控件数据绑定扩展（V0.2） | `label.BindText(vm, nameof(vm.Title), m => m.Title)` |

下面按日常使用顺序逐个说明。

---

## 1. 用 `MacApp` 几行代码启动窗口

以前启动一个窗口需要分别初始化 `Win32PlatformHost` / `LinuxPlatformHost`、`MacWindowOptions`、`MacPlatformOptions`、`MacWindowRoot`，再手动把 `MacToastManager`、`MacNotificationCenter`、`MacDrawer` 叠进内容区。

现在通过 `MacApp.Create()` 一次配齐即可，不需要手写平台判断代码（运行时会自动发现已引用的 `MacUI.Sharp.Win32` 或 `MacUI.Sharp.Linux`）：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Theme;

MacApp.Create()
    .UseTitle("Hello MacUI.Sharp", "统一入口示例")
    .UseSize(960, 640, minWidth: 640, minHeight: 420)
    .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
    .UseLanguage(MacLocalization.ChineseSimplified)
    .UseMinimizeEffect(MacWindowMinimizeEffect.Genie)
    .UseContent(root =>
    {
        var darkSwitch = new MacSwitch(false, "深色模式");
        darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

        var toastBtn = new MacPushButton("弹出提示", MacButtonVariant.Primary);
        toastBtn.Clicked += () => MacMessage.Success("你好，MacUI.Sharp！");

        return new MacCard("欢迎使用 MacUI.Sharp", "V0.2-RC")
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(darkSwitch, toastBtn)
        }.WithMargin(24f);
    })
    .Run();
```

### 常用链式配置项

- `UseTitle(title, subtitle?)`：设置标题栏文字与可选副标题。
- `UseSize(width, height, minWidth?, minHeight?)`：设置初始窗口尺寸与最小尺寸。
- `UseBorderlessChrome(bool)` / `UseResizable(bool)`：控制无边框自定义标题栏和窗口缩放。
- `UseTheme(...)` / `UseLanguage(...)`：初始化全局主题与语言（会自动同步到 `MacConfig`）。
- `UseMinimizeEffect(effect, durationMs)`：配置最小化/还原过渡效果（`None`、`Genie`、`Scale`）。
- `UseHighDpi(bool)` / `UseTextRendering(MacTextRenderingMode)`：控制每显示器高分屏缩放（默认开启）与文字清晰度模式（默认 `Auto` / ClearType 像素对齐）。
- `UseIcon(MacImageSource)` / `UseBackdrop(MacWindowBackdropType)` / `FollowSystemTheme(bool)`：配置任务栏窗口图标、Windows 11 Mica/Acrylic/Tabbed 材质与跟随系统深浅色外观（V0.2）。
- `PreferWayland(bool)` / `OnClosing(handler)` / `UseHotkey(key, modifiers, handler)`：可选启用 Linux 原生 Wayland、拦截窗口关闭确认与注册启动快捷键（V0.2）。
- `UsePerformanceMode(MacPerformanceMode)`：配置全局性能模式（`HighQuality` 极致画质、`Balanced` 智能均衡默认、`PowerSaver` 极致省电）。
- `UseTargetFps(int)` / `UseFrameRateMode(MacFrameRateLimitMode, int)` / `UseUnlimitedFrameRate(bool)`：配置自定义动画帧率上限（支持 `15–10000` FPS）或彻底解锁动画帧率（自动关闭 VSync；静止画面仍以 0 FPS 休眠）。
- `UseRenderOnDemand(bool)` / `UseSoftwareRenderer(bool)`：按需渲染与强制软件渲染。
- `UseSidebar(root => sidebar)`：挂载左侧 `MacSidebar` 导航栏。
- `ConfigureWindow((root, window) => ...)`：在进入消息循环前拿到 `MacWindowRoot` 与底层 `IPlatformWindow` 做补充设置（例如挂托盘图标或全局快捷键）。
- `UseHost(host)` / `UseHostFactory(factory)`：显式提供自定义平台宿主，或在自动化测试中注入假宿主。

### 无头构建：`BuildRoot()`

写单元测试或离线渲染截图时不需要真正拉起系统窗口，把末尾的 `.Run()` 换成 `.BuildRoot()` 即可得到完整的 `MacWindowRoot`（同样自动挂载了 `MacFeedbackHost` 并注册了 `MacUIContext`）：

```csharp
MacWindowRoot root = MacApp.Create()
    .UseTitle("Headless Test")
    .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass)
    .UseContent(new MacLabel("离线渲染内容"))
    .BuildRoot();

// BuildRoot() 之后即可直接调用 MacMessage / MacNotification / MacModal / MacDrawerHost
MacMessage.Info("测试消息");
```

---

## 2. 全局配置中心：`MacConfig`

`MacConfig` 把主题、语言、渲染偏好和最小化动画集中在同一个静态类里管理。凡是通过 `MacApp` 启动或调用 `MacConfig.AttachWindow(root, platformWindow)` 绑定过的窗口，都会在配置变更时**自动刷新**（Windows 11 下还会同步深色标题栏 DWM 提示）。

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

// 修改强调色
MacConfig.SetAccent(MacAccentColor.Purple);

// 一次性设置完整主题
MacConfig.SetTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Green);

// 切换语言（直接与 MacLocalization.Current 同步，并自动触发布局重绘）
MacConfig.Language = MacLocalization.ChineseSimplified;
MacConfig.ToggleLanguage();

// 调整窗口最小化动画
MacConfig.SetMinimizeEffect(MacWindowMinimizeEffect.Genie, durationMs: 360);

// 调整高分屏文字渲染模式（Auto / ClearTypeGridFit / AntiAliasGridFit / SmoothAntiAlias）
MacConfig.SetTextRenderingMode(MacTextRenderingMode.ClearTypeGridFit);

// V0.2：跟随系统外观 & 全局窗口背景材质（None / Mica / MicaAlt / Acrylic / Tabbed）
MacConfig.FollowSystemTheme = true;
MacConfig.SetBackdrop(MacWindowBackdropType.Mica);

// 性能模式与动画帧率控制（HighQuality / Balanced / PowerSaver；支持自由解锁帧率）
MacConfig.PerformanceMode = MacPerformanceMode.Balanced;
MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.FixedCap, targetFps: 144);
MacConfig.UnlockFrameRate = true; // 解锁无上限并自动关闭 VSync（静止界面仍 0 FPS 休眠）

// 监听全局变化
MacConfig.ThemeChanged += theme => Console.WriteLine($"当前主题：{theme.Mode} / {theme.Style}");
MacConfig.MinimizeEffectChanged += (effect, ms) => Console.WriteLine($"最小化效果：{effect} ({ms}ms)");
MacConfig.PerformanceModeChanged += mode => Console.WriteLine($"性能模式：{mode}");
MacConfig.FrameRatePolicyChanged += (mode, fps) => Console.WriteLine($"帧率策略：{mode} ({fps} FPS)");
```

更多关于三档性能模式、持久 GPU 保留层局部重绘与无上限帧率解锁的细节，请参见 [性能模式、帧率解锁与渲染优化](./performance-and-frame-rate.md)。

如果你手动创建了多个 `MacWindowRoot` 窗口，只要用 `AttachWindow` 挂上去即可联动；内部使用弱引用保存，同时返回的 `IDisposable` 也可以在窗口关闭时主动解除绑定：

```csharp
using IDisposable binding = MacConfig.AttachWindow(secondRoot, secondPlatformWindow);
```

需要恢复框架初始默认值时，调用 `MacConfig.ResetDefaults()` 即可。

---

## 3. 一行反馈：`MacMessage`、`MacNotification`、`MacModal`、`MacDrawerHost`

通过 `MacApp.Create()` 构建的窗口会自动在内容区上方套一层 `MacFeedbackHost`（内置 `MacDrawer`、`MacNotificationCenter` 和 `MacToastManager`），并注册到 `MacUIContext`。在任意按钮事件、菜单回调或业务代码里都可以直接调用，不用层层透传窗口引用。

如果在窗口尚未注册时误调用了这些方法，它们不会抛异常，而是安全地返回 `false`。

### 3.1 顶部轻提示：`MacMessage`

```csharp
MacMessage.Success("设置已保存");
MacMessage.Info("正在后台同步…", durationSeconds: 2.5);
MacMessage.Warning("网络连接不稳定");
MacMessage.Error("导出失败，请检查文件权限");

// 清除当前全部 Toast
MacMessage.Clear();
```

### 3.2 右上角通知卡片：`MacNotification`

通知卡片会自动读取当前窗口标题作为应用名，并按当前语言显示本地化时间戳（中文显示“刚刚”，英文显示“now”）：

```csharp
MacNotification.Success(
    title: "导出完成",
    message: "report-2026.pdf 已保存到文档目录。",
    durationSeconds: 5.0,
    actionText: "打开目录",
    onAction: () => Console.WriteLine("打开文件所在位置"));

MacNotification.Warning("发现新版本", "MacUI.Sharp 0.2 已发布。");
MacNotification.Error("同步中断", "远程服务器返回 503，稍后将自动重试。");
```

### 3.3 模态对话框与顶部 Sheet：`MacModal`

内置按钮文字（好 / 取消 / 删除 / 完成）会自动跟随 `MacLocalization.Current` 切换，也可以通过可选参数自定义文案：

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

// 顶部下拉 Sheet 面板（自带底部按钮栏）
var form = new MacStackPanel(MacOrientation.Vertical, 10f)
    .AddRange(
        new MacLabel("新文件夹名称"),
        new MacTextField("未命名文件夹"));

MacModal.ShowSheet(
    title: "新建文件夹",
    content: form,
    subtitle: "将创建在当前工作区根目录",
    onConfirm: () => MacMessage.Success("文件夹已创建"));
```

### 3.4 滑出抽屉：`MacDrawerHost`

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

如果你没有使用 `MacApp`，而是自己组装 `MacWindowRoot`，同样可以通过 `MacUIContext.Register(...)` 启用上面的全部静态反馈入口：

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

## 4. 异步多线程防卡顿、防抖与节流：`MacDispatcher`

MacUI.Sharp 采用标准的桌面 UI 单线程渲染 + 后台异步线程模型（与 WPF / Avalonia 一致）：在 `Win32PlatformHost.Run` 和 `LinuxPlatformHost.Run` 启动期间，框架会自动安装 **`MacUiSynchronizationContext`** 并绑定 `MacDispatcher`。

- **原生 `async` / `await` 自动回切 UI 线程**：在按钮点击等事件里 `await Task.Run(...)` 或 `await httpClient.GetStringAsync(...)` 后，代码会自动恢复在 UI 线程上，直接更新控件即可，既不会阻塞窗口消息循环，也无需手写繁琐的线程切换；
- **一键后台卸载（`RunBackgroundAsync`）**：把同步耗时操作（数据库查询、文件读写、大数组计算）扔进线程池执行，完成后自动把结果或异常安全切回 UI 线程；
- **线程安全检查**：提供 `MacDispatcher.CheckAccess()`、`MacDispatcher.VerifyAccess()` 与 `MacDispatcher.UiThreadId`；在无头单元测试环境下则自动内联执行。

### 4.1 推荐写法：直接 `async / await` 或 `RunBackgroundAsync`

```csharp
using System.Threading.Tasks;
using MacUI.Sharp.Facades;

// 方式 1：直接在事件中 async/await（自动由 MacUiSynchronizationContext 切回 UI 线程）
loadButton.Clicked += async () =>
{
    loadButton.IsEnabled = false;
    try
    {
        string result = await Task.Run(() => HeavySyncQuery());
        statusLabel.Text = result;      // 已安全回到 UI 线程！
        MacMessage.Success("加载完成");
    }
    finally
    {
        loadButton.IsEnabled = true;
    }
};

// 方式 2：使用 MacDispatcher.RunBackgroundAsync 一行卸载耗时任务并自动回切 UI
await MacDispatcher.RunBackgroundAsync(
    work: () => LoadDataFromDisk(),
    onUiCompleted: data =>
    {
        statusLabel.Text = data;
        MacMessage.Success("加载完成");
    },
    onUiError: ex => MacMessage.Error($"加载失败：{ex.Message}"));

// 方式 3：在任意后台线程手动投递或异步等待 UI 线程执行
MacDispatcher.Post(() => statusLabel.Text = "后台推送更新");
string title = await MacDispatcher.InvokeAsync(() => root.TitleBar.Title);
await MacDispatcher.InvokeTaskAsync(async () =>
{
    await Task.Delay(100);
    statusLabel.Text = "异步 UI 操作完成";
});
```

### 4.2 输入防抖（`Debounce`）与高频节流（`Throttle`）

搜索框实时联想非常适合用 `Debounce`——连续输入时自动重置计时器，只把最后一次结果派发回 UI 线程：

```csharp
searchField.TextChanged += keyword =>
{
    MacDispatcher.Debounce("global-search", delayMs: 250, () =>
    {
        RunSearch(keyword);
    });
};

// 需要提前取消某个防抖任务时：
MacDispatcher.CancelDebounce("global-search");
```

对于滚动同步、拖拽预览这类高频事件，可以用 `Throttle` 限制执行频率（返回 `bool` 表示本次是否实际触发）：

```csharp
bool executed = MacDispatcher.Throttle("preview-refresh", intervalMs: 100, () =>
{
    RefreshPreview();
});
```

---

## 5. 强类型消息总线：`MacEventHub`

当侧边栏、顶部工具栏和深层子页面之间需要互相通知状态变化，又不想把事件一层层往上冒泡时，可以用 `MacEventHub` 发送强类型消息（推荐使用 `record` 或 `readonly record struct` 定义消息体）：

```csharp
using MacUI.Sharp.Facades;

public sealed record ProjectOpenedMessage(string ProjectPath);

// 订阅消息，保留返回的 IDisposable 以便在页面销毁时取消订阅
using IDisposable sub = MacEventHub.Subscribe<ProjectOpenedMessage>(msg =>
{
    MacMessage.Info($"已打开项目：{msg.ProjectPath}");
});

// 只接收一次的一次性订阅（触发前自动退订，即使重入发布也不会重复执行）
MacEventHub.SubscribeOnce<ProjectOpenedMessage>(msg =>
{
    Console.WriteLine($"首次打开：{msg.ProjectPath}");
});

// 在任意位置发布消息
MacEventHub.Publish(new ProjectOpenedMessage(@"D:\Work\DemoApp"));
```

`MacEventHub.Publish<TMessage>` 在触发回调前会先拍下订阅者快照，并检查取消标记；因此在回调函数内部安全地新增订阅、取消自己或其他订阅者，都不会抛出集合修改异常。

---

## 6. V0.2 新增桌面能力快捷入口

V0.2 还补齐了 **`MacFileDialog`**（系统原生文件/目录选择器）、**`MacWindowManager`**（多窗口与模态子窗口）、**`MacHotkeyManager`**（`root.Hotkeys` 快捷键管理）与 **`MacBindableObject`**（一行 MVVM 绑定扩展）。完整用法与代码示例请参见 [V0.2 平台能力与脚手架指南](/usage/v02-platform-and-dx)。
