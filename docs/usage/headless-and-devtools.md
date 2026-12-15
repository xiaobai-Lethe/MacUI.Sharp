# 无头自动化测试与内置 `F12` 开发者工具

桌面 UI 的日常开发与维护里，最容易消耗时间往往是两件事：**在 CI 里稳定回归界面交互和像素外观**，以及**在本地运行窗口时快速定位“为什么布局偏了、为什么多刷了一帧、为什么焦点没切过去”**。

自 **MacUI.Sharp `V0.9` 系列**起（当前版本 **`V1.0-BETA` / `1.0.0-beta.1`**），框架一次性补齐了这两条工程闭环：

1. **全新独立 NuGet 包 `MacUI.Sharp.Headless`**：提供零窗口、零 GPU、零 X11/Wayland 合成器、零 Win32 句柄的确定性无头 UI 自动化测试 SDK，内置 `MacTestSession`、`MacVisualTreeQuery` 视觉树查询 DSL、`MacSnapshotAssert`（离屏 Skia 渲染API 黄金 PNG 像素差分与感知 dHash）以及 `MacAppBuilder.UseHeadless()` 完整应用引导。
2. **内置 `F12` 开发者工具（`MacDevToolsOverlay`）**：直接内置在核心库 `MacUI.Sharp`（`MacUI.Sharp.Diagnostics`）中，无需额外安装包，全程**零运行时反射**、100% 兼容 **`.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`（含 NativeAOT / IL 裁剪）**，按 `F12` 即可呼出五大交互面板与四项实时可视化叠加层。

```mermaid
flowchart LR
    subgraph Headless["CI / 自动化测试 (MacUI.Sharp.Headless)"]
        Builder["MacApp.Create().UseHeadless()"] --> Host["MacHeadlessPlatformHost<br/>MacHeadlessWindow (虚拟屏/内存剪贴板)"]
        Session["MacTestSession<br/>指针 / 键盘 / IME / 虚拟时钟"] --> Root["MacWindowRoot<br/>公共无头输入分发 + 视觉树"]
        Root --> Query["MacVisualTreeQuery<br/>Name / AutomationId / Class / A11yRole"]
        Root --> Snap["MacSnapshotAssert<br/>离屏 Skia 渲染API · Golden PNG · dHash"]
    end

    subgraph DevTools["本地运行与调试 (MacDevToolsOverlay · F12)"]
        Enable["UseDevTools(MacKey.F12)<br/>root.EnableDevTools() / Demo --devtools"] --> Overlay["MacDevToolsOverlay"]
        Overlay --> Tabs["5 大面板<br/>VisualTree · Properties · Events · Accessibility · Performance"]
        Overlay --> Visuals["4 项实时叠加层<br/>Picker · LayoutBounds · DirtyRectHeatmap · PerformanceHud"]
    end
```

---

## 第一部分：`MacUI.Sharp.Headless` 无头自动化测试 SDK

### 1.1 安装与零显示服务器 CI 优势

在你的测试项目（如 xUnit、NUnit 或 MSTest 工程）中安装 **`MacUI.Sharp.Headless`（`1.0.0-beta.1`）**：

```bash
dotnet add package MacUI.Sharp.Headless --version 1.0.0-beta.1
```

该包会自动传递引入核心库 `MacUI.Sharp` 与离屏矢量渲染实现 `MacUI.Sharp.Skia`，并具备以下面向工程与 CI 的特性：

- **零显示服务器、零 GPU、零原生窗口**：在标准 Linux 容器或 Windows CI Runner 上直接运行 `dotnet test`，**不需要** `Xvfb`、不需要 Wayland 合成器、不需要显示器或显卡驱动，也不会弹出任何 Win32/X11 窗口抢占焦点。
- **全目标框架与 NativeAOT 就绪**：完整支持 `net48;net8.0;net9.0;net10.0;net11.0`，并在 `.NET 8–11` 上标记 `IsTrimmable=true` 与 `IsAotCompatible=true`，查询与断言链路全程零反射。
- **确定性时间与渲染**：跳过脆弱的 `Thread.Sleep` 和系统真实时钟抖动，通过虚拟时钟按固定步长推进弹簧、过渡与定时动画，每次测试结果完全可复现。

---

### 1.2 全能测试会话：`MacTestSession`

`MacTestSession`（命名空间 `MacUI.Sharp.Headless`）是编写控件和页面端到端测试的主入口。它在内部托管一个 `MacWindowRoot` 与独立的 `InMemoryClipboard`，构造时即自动完成首次 `Layout()`，并采用流式链式 API 设计。

#### 创建测试会话：`Create` 与 `FromWindow`

- **`MacTestSession.Create(MacElement content, float width = 960f, float height = 640f, float dpiScale = 1f, MacTheme? theme = null)`**：把任意待测控件或页面容器包装进全新 `MacWindowRoot`，并在 `Dispose()` 时负责回收资源。
- **`MacTestSession.FromWindow(MacWindowRoot root, float width = 960f, float height = 640f, float dpiScale = 1f)`**：接管已装配好的 `MacWindowRoot`（例如通过 `MacApp.Create()...BuildRoot()` 或自定义工厂构造的完整窗口），释放会话时自动还原其原有剪贴板。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Theme;

// 方式 A：直接围绕控件或页面容器创建测试会话
var form = BuildLoginPage();
using var session = MacTestSession.Create(
    content: form,
    width: 800f,
    height: 600f,
    dpiScale: 2f,
    theme: MacTheme.Dark(MacVisualStyle.LiquidGlass));

// 方式 B：接管完整构建的 MacWindowRoot
MacWindowRoot windowRoot = BuildFullStudioWindow();
using var windowSession = MacTestSession.FromWindow(windowRoot, width: 1280f, height: 820f, dpiScale: 1f);
```

#### 会话核心能力速查

| 能力分组 | 成员与签名 | 说明 |
| :--- | :--- | :--- |
| **视口与生命周期** | `Layout()`、`Resize(width, height)`、`SetDpiScale(dpiScale)`、`SetWindowActive(isActive)`、`GetElementCenter(element)` | 刷新两阶段布局、动态调整测试视口或 DPI 缩放（用于 Retina 快照）、切换窗口激活态并计算元素在窗口坐标系下的精确中心点 |
| **指针模拟** | `MoveTo(point/element, modifiers)`、`Click(point/element, button, modifiers, clickCount)`、`DoubleClick(point/element)`、`RightClick(point/element)`、`Drag(from, to, steps = 8, button, modifiers)`、`ScrollWheel(point/element, deltaX, deltaY, modifiers)` | 直接走 `MacWindowRoot` 与真实平台一致的指针命中、捕获、浮层轻触关闭（Light-Dismiss）、Tooltip 与滚动路由；所有方法同时提供 `MacPoint` 与 `MacElement` 重载 |
| **键盘、文本与 IME** | `KeyDown(key, modifiers, isRepeat)`、`KeyUp(key, modifiers)`、`PressKey(key, modifiers, isRepeat)`、`TypeText(text)`、`SendImeComposition(preedit, cursorIndex, isActive = true, isCommitted = false, clauses = null)` | 模拟快捷键、组合键、逐段文本输入（`TypeText` 会自动把 `\r\n`/`\n`/`\r` 转为 `MacKey.Enter`，把 `\t` 转为 `MacKey.Tab`）以及带分段属性（`MacImeClauseSpan`）的中日韩 IME 预编辑与上屏提交 |
| **剪贴板控制** | `SetClipboardText(text)`、`GetClipboardText()`、`session.Clipboard`（`InMemoryClipboard`） | 测试隔离的内存剪贴板，支持纯文本快捷读写及完整 `IRichClipboard` 多格式操作，完全不污染宿主机系统剪贴板 |
| **确定性虚拟时钟** | `StepTime(totalSeconds, steps = 1)`、`PumpUntilIdle(maxSeconds = 2.0, stepSeconds = 1.0 / 60.0)`、`VirtualClockSeconds` | 按固定步长确定性推进弹簧物理、过渡与控件动画；`PumpUntilIdle` 在所有动画收敛后自动提前停止并返回执行的步数 |
| **无头帧校验与导出** | `RenderToRecordingCanvas()`、`RenderToPngBytes()`、`RenderedFrameCount`、`FocusedElement`、`LastPointerPosition` | 输出绘制指令画布（自动校验 `SaveDepth == 0` 防止漏 `Restore`）或经离屏 Skia 渲染API 栅格化的无损 PNG 字节流 |

#### 实战示例：指针、键盘、中文 IME、剪贴板与虚拟时钟联动测试

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using Xunit;

public sealed class LoginAndEditorHeadlessTests
{
    [Fact]
    public void UserCanTypeWithIme_CopyPaste_DragSlider_AndSubmitForm()
    {
        var nameInput = new MacTextField("请输入昵称") { Name = "NameInput", AutomationId = "login.name" };
        var volumeSlider = new MacSlider(0, 100, 20) { Name = "VolumeSlider", Width = 220f };
        var submitBtn = new MacPushButton("提交", MacButtonVariant.Primary) { Name = "SubmitButton" };
        var resultLabel = new MacLabel("待提交") { Name = "ResultLabel" };

        submitBtn.Clicked += () => resultLabel.Text = $"{nameInput.Text}:{volumeSlider.Value:0}";

        var panel = new MacStackPanel(MacOrientation.Vertical, 12f)
            .AddRange(nameInput, volumeSlider, submitBtn, resultLabel);

        using var session = MacTestSession.Create(panel, width: 640f, height: 480f);

        // 1. 点击输入框并模拟中文 IME 组合预编辑 -> 上屏提交
        session
            .Click(nameInput)
            .SendImeComposition("nihao", cursorIndex: 5, isActive: true, isCommitted: false)
            .SendImeComposition("你好", cursorIndex: 2, isActive: false, isCommitted: true)
            .TypeText("世界");

        Assert.Equal("你好世界", nameInput.Text);
        Assert.Same(nameInput, session.FocusedElement);

        // 2. 借助隔离的内存剪贴板验证 Ctrl+A / Ctrl+C
        session
            .PressKey(MacKey.A, MacKeyModifiers.Control)
            .PressKey(MacKey.C, MacKeyModifiers.Control);
        Assert.Equal("你好世界", session.GetClipboardText());

        // 3. 模拟在滑块左端拖到右端（8 步线性插值）
        MacPoint sliderLeft = new(volumeSlider.Bounds.Left + 8f, volumeSlider.Bounds.CenterY);
        MacPoint sliderRight = new(volumeSlider.Bounds.Right - 8f, volumeSlider.Bounds.CenterY);
        session.Drag(sliderLeft, sliderRight, steps: 8);
        Assert.True(volumeSlider.Value > 90.0);

        // 4. 点击提交并推进虚拟时钟直到按钮按压弹簧动画完全静止
        session.Click(submitBtn);
        int pumpedSteps = session.PumpUntilIdle(maxSeconds: 2.0, stepSeconds: 1.0 / 60.0);
        Assert.True(pumpedSteps >= 0);
        Assert.StartsWith("你好世界:", resultLabel.Text);

        // 5. 验证完整帧渲染的画布状态栈严格平衡（SaveDepth == 0）
        var recorded = session.RenderToRecordingCanvas();
        Assert.True(recorded.HasCommand("DrawText"));
    }
}
```

::: tip 精确控制过渡中间态
如果需要断言某个过渡动画在特定时刻（例如第 `0.25` 秒）的中间状态，调用 `session.StepTime(0.25, steps: 15)` 即可按 `1/60s` 步长精准推进 15 帧，既不会像单步大 `dt` 那样跳过中间状态，也完全不依赖系统真实墙钟。
:::

---

### 1.3 视觉树查询 DSL：`MacVisualTreeQuery`

`MacVisualTreeQuery`（命名空间 `MacUI.Sharp.Headless`）为 **`MacElement`** 与 **`MacTestSession`** 同时提供了一组零反射、深度优先且带防环保护的扩展查询方法。查询 `MacWindowRoot` 或 `MacTestSession` 时，会自动覆盖 `TitleBar`、`Sidebar`、`Content`、`ActiveOverlay`、`FeedbackOverlay`、`PopupLayer` 以及当前已打开的弹出层内容，测试右键菜单或下拉弹窗时无需手动钻取内部字段。

| 扩展方法 | 返回类型 | 说明 |
| :--- | :--- | :--- |
| `FindByName(name)` / `FindByName<T>(name)` | `MacElement?` / `T?` | 按 `MacElement.Name` 精确序数（Ordinal）匹配首个元素，泛型版同时按目标控件类型过滤 |
| `FindByAutomationId(automationId)` / `FindByAutomationId<T>(automationId)` | `MacElement?` / `T?` | 按 `MacElement.AutomationId` 精确序数匹配首个元素，推荐作为稳定的自动化测试锚点 |
| `FindAll<T>(Func<T, bool>? predicate = null)` | `IReadOnlyList<T>` | 深度优先收集子树中所有满足可选谓词的 `T` 类型控件 |
| `FindFirst<T>(Func<T, bool>? predicate = null)` | `T?` | 返回首个满足可选谓词的 `T` 类型控件 |
| `FindByClass(className)` / `FindByClass<T>(className)` | `IReadOnlyList<MacElement>` / `IReadOnlyList<T>` | 按样式类（`MacElement.Classes` / `HasClass`，忽略首尾空白与大小写）检索控件 |
| `FindByAccessibilityRole(MacAccessibilityRole role)` | `IReadOnlyList<MacElement>` | 按语义无障碍角色（如 `Button`、`TextBox`、`DataGrid`、`TabItem` 等）检索控件 |
| `FindAtPoint(MacPoint windowPoint)` | `MacElement?` | 对 `MacWindowRoot` 或 `MacTestSession` 执行真实窗口 DIP 坐标命中测试（遵循浮层、模态遮罩、可见性与 `RenderTransform`） |
| `DumpVisualTree(int maxDepth = 32)` | `string` | 导出可读的多行缩进视觉树诊断快照，在断言失败时直接打印定位结构问题 |

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Primitives;
using Xunit;

using var session = MacTestSession.Create(BuildSettingsPage(), width: 960f, height: 640f);

// 按 Name / AutomationId / 样式类 / 泛型谓词 / 无障碍角色定位控件
var saveButton = session.FindByAutomationId<MacPushButton>("settings.save");
var titleLabel = session.FindByName<MacLabel>("SectionTitle");
var primaryButtons = session.FindByClass<MacPushButton>("primary-action");
var enabledSwitches = session.FindAll<MacSwitch>(sw => sw.IsEnabled);
var allButtons = session.FindByAccessibilityRole(MacAccessibilityRole.Button);

// 窗口坐标命中测试
MacElement? hit = session.FindAtPoint(new MacPoint(120f, 84f));

// 调试或断言失败时输出完整视觉树结构
string dump = session.DumpVisualTree(maxDepth: 12);
/* 输出示例：
MacWindowRoot Bounds=(0, 0, 960, 640) Visible=true Focused=false AccessibilityRole=Window
  MacTitleBar Bounds=(0, 0, 960, 44) Visible=true Focused=false AccessibilityRole=TitleBar
  MacStackPanel Bounds=(0, 44, 960, 596) Visible=true Focused=false AccessibilityRole=Pane
    MacLabel Name="SectionTitle" Bounds=(24, 68, 200, 26) Visible=true Focused=false AccessibilityRole=Text
    MacPushButton AutomationId="settings.save" Bounds=(24, 110, 120, 32) Visible=true Focused=false Classes=[primary-action] AccessibilityRole=Button
*/
```

---

### 1.4 离屏 Skia 渲染API 快照与黄金 PNG 断言：`MacSnapshotAssert`

除了行为和树结构断言，**`MacSnapshotAssert`**（命名空间 `MacUI.Sharp.Headless`）基于 `MacUI.Sharp.Skia` 离屏软件表面渲染API，提供了一套完整的**视觉回归测试（Visual Regression Testing）**工具：

- **离屏无损 PNG 渲染**：
  - `MacSnapshotAssert.RenderToPngBytes(MacWindowRoot root, MacSize logicalSize, float dpiScale = 1f)`
  - `MacSnapshotAssert.RenderToPngBytes(MacElement element, MacSize logicalSize, float dpiScale = 1f, MacColor? clearColor = null)`
  - 也可直接复用活跃会话的 `session.RenderToPngBytes()`。
- **像素级差分与洋红色（`#FF00FF`）差分图**：
  - `MacSnapshotAssert.ComparePngBytes(expectedPng, actualPng, channelTolerance = 2, generateDiffImage = false)` 将两张图统一解码为规范化 `BGRA8888` 缓冲区，逐像素统计超出通道容差的差异比例（`DifferentPixelRatio`）、最大单通道差值（`MaxChannelDelta`）与平均绝对误差（`MeanAbsoluteError`），返回不可变的 **`MacImageDiffResult`**。
  - 当传入 `generateDiffImage: true` 时，`result.DiffPngBytes` 会生成一张**直观的视觉差分 PNG**：一致区域渲染为压暗灰度背景保留布局上下文，所有差异像素高亮为醒目的**洋红色（`#FF00FF`）**；即便两图分辨率不一致也能安全生成对比图供 CI 产物排查。
- **黄金基线文件比对（Golden File Workflow）**：
  - `MacSnapshotAssert.CompareGoldenFile(goldenPngPath, actualPng, maxDifferentPixelRatio = 0.002, channelTolerance = 2, updateGoldenIfMissing = false, generateDiffImage = false)`
  - 首次录制基线时设置 `updateGoldenIfMissing: true`（例如由环境变量 `UPDATE_GOLDENS=1` 控制），缺失时会自动建目录写入新黄金图；常规 CI 保持 `false`，基线缺失立即报错。
- **64 位感知梯度哈希（dHash）**：
  - `MacSnapshotAssert.ComputePerceptualHash64(pngBytes)` 将图像重采样至 `9×8` 灰度网格（Rec. 601 亮度权重）并比较相邻水平梯度生成 64 位指纹，再通过 `MacSnapshotAssert.HammingDistance(hashA, hashB)`（范围 `0..64`）度量视觉相似度。对于跨操作系统字体微调（Windows ClearType / Linux FreeType）或跨 DPI 对比场景，dHash 能有效区分“细微字形抗锯齿抖动”和“真实布局/颜色回归”。

```csharp
using System;
using System.IO;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

public sealed class VisualRegressionTests
{
    [Fact]
    public void CardSnapshot_MatchesGoldenBaseline_AndPerceptualHash()
    {
        var card = new MacCard("版本发布", "MacUI.Sharp V1.0-BETA")
        {
            Content = new MacPushButton("立即部署", MacButtonVariant.Primary)
        };

        using var session = MacTestSession.Create(
            card,
            width: 480f,
            height: 260f,
            dpiScale: 2f,
            theme: MacTheme.Light(MacVisualStyle.LiquidGlass));
        session.PumpUntilIdle();

        byte[] actualPng = session.RenderToPngBytes();

        string goldenPath = Path.Combine("Snapshots", "release-card-light-2x.png");
        bool recordIfMissing = string.Equals(
            Environment.GetEnvironmentVariable("UPDATE_GOLDENS"),
            "1",
            StringComparison.Ordinal);

        MacImageDiffResult diff = MacSnapshotAssert.CompareGoldenFile(
            goldenPngPath: goldenPath,
            actualPng: actualPng,
            maxDifferentPixelRatio: 0.002, // 允许最多 0.2% 像素差异
            channelTolerance: 2,           // 每通道允许 ±2 级抗锯齿微差
            updateGoldenIfMissing: recordIfMissing,
            generateDiffImage: true);

        if (!diff.IsMatch(maxDifferentPixelRatio: 0.002))
        {
            // 把洋红色 (#FF00FF) 差分图写入测试输出目录，方便在 CI Artifacts 中直接查看
            if (diff.DiffPngBytes is not null)
                File.WriteAllBytes(Path.Combine("TestArtifacts", "release-card-diff.png"), diff.DiffPngBytes);

            diff.ThrowIfMismatch(maxDifferentPixelRatio: 0.002, context: nameof(CardSnapshot_MatchesGoldenBaseline_AndPerceptualHash));
        }

        // 也可配合 64 位感知 dHash 做跨平台字形提示容忍校验
        byte[] goldenBytes = File.ReadAllBytes(goldenPath);
        ulong goldenHash = MacSnapshotAssert.ComputePerceptualHash64(goldenBytes);
        ulong actualHash = MacSnapshotAssert.ComputePerceptualHash64(actualPng);
        int hamming = MacSnapshotAssert.HammingDistance(goldenHash, actualHash);
        Assert.InRange(hamming, 0, 2);
    }
}
```

---

### 1.5 使用 `UseHeadless()` 驱动完整 `MacAppBuilder` 应用

如果你希望直接测试应用真正的启动装配链（含 `MacConfig`、`MacFeedbackHost`、`MacWindowManager`、`MacDispatcher`、全局热键、关闭拦截与多窗口协同），可以在 `MacAppBuilder` 上链式调用 **`.UseHeadless(...)`**（由 `MacHeadlessExtensions` 提供）：

- **自动注册 Skia 文本与图像服务**：`UseHeadless()` 内部会幂等调用 `MacHeadlessExtensions.EnsureSkiaRegistered()`，绑定 `SkiaTextMeasurer`、`SkiaHarfBuzzTextShaper`、`SkiaAnimatedImageDecoder` 与 `SkiaResourceCaches` DPI 监听，确保无头模式下的文字测量、折行和图像解码与真实桌面完全一致。
- **默认不阻塞 CI（`AutoQuitOnRun = true`）**：`MacHeadlessPlatformHost` 默认在 `Run()` 时展示主窗口、排空待处理 UI 队列、泵送 `AutoRunFrameCount`（默认 `1`）帧并干净退出，避免测试进程挂死；也可以将 `AutoQuitOnRun = false` 来测试后台线程 `MacDispatcher.Post` 与主动 `Quit()` / 关闭流程。
- **全套桌面能力模拟**：`MacHeadlessWindow` 实现了 `IPlatformWindow` 以及性能模式、脏矩形呈现、IME、高级窗口状态、任务栏提醒、最大尺寸约束和 OS 拖拽等全部可选能力接口，同时暴露 `FrameCount`、`LastRenderedPngBytes`、`LastRecordingCanvas`、`LastCursor`、`LastImeCaretRect` 等可观测属性供断言。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

public sealed class AppBootstrapHeadlessTests
{
    [Fact]
    public void AppBuilder_UseHeadless_RunsStartupPipelineWithoutOsWindow()
    {
        using var host = MacHeadlessExtensions.CreateHeadlessHost(
            dpiScale: 2f,
            defaultScreenSize: new MacSize(1920f, 1080f));

        // 开启在 Run() 期间用离屏 Skia 渲染API 捕获首帧 PNG
        host.RenderWithSkiaOnRun = true;
        host.AutoRunFrameCount = 2;

        // 可选：模拟自定义双屏拓扑以验证 MacScreen 查询逻辑
        host.SetScreens(new[]
        {
            new MacScreenInfo("Headless-Primary", new MacRect(0, 0, 3840, 2160), new MacRect(0, 0, 3840, 2080), dpiScale: 2f, refreshRateHz: 120, isPrimary: true),
            new MacScreenInfo("Headless-Secondary", new MacRect(3840, 0, 1920, 1080), new MacRect(3840, 0, 1920, 1040), dpiScale: 1f, refreshRateHz: 60, isPrimary: false)
        });

        int screensSeen = 0;

        MacApp.Create()
            .UseHeadless(host)
            .UseTitle("CI Headless App")
            .UseSize(1024, 640)
            .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseContent(_ => new MacCard("启动自检", "无窗口、无 GPU 环境下正常运行"))
            .ConfigureWindow((root, window) =>
            {
                // 投递到 UI 队列，在 host.Run() 注册虚拟屏幕提供程序后读取 MacScreen
                host.PostToUiThread(() => screensSeen = MacScreen.AllScreens.Count);
                // 也可按需手动推进虚拟时间或额外泵送帧
                host.AdvanceTime(0.1);
            })
            .Run();

        byte[]? capturedFrame = host.MainWindow?.LastRenderedPngBytes;
        Assert.Equal(2, screensSeen);
        Assert.NotNull(capturedFrame);
        Assert.True(capturedFrame!.Length > 100);
    }
}
```

#### 在 GitHub Actions 无头 CI 中直接运行

不需要安装 `xvfb` 或图形驱动，一行标准 `dotnet test` 即可在 `ubuntu-latest` 和 `windows-latest` 上跑通交互 + 视觉回归全套测试：

```yaml
- name: Run headless UI & snapshot regression tests
  run: dotnet test tests/MyApp.UiTests/MyApp.UiTests.csproj -c Release --no-restore
```

---

### 1.6 真实应用端到端回归与 500 轮泄漏/压力验证实践

仓库自身已将 `MacUI.Sharp.Headless` 深度用于两类高强度的发布前验证门禁，均在 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）上零显示服务器全自动运行：

- **三栏实战应用 `MacNotes` 无头 E2E 回归**：内置的三栏仿 Apple Notes Markdown 笔记应用 **`samples/MacNotes`**（本地可直接执行 `dotnet run --project samples/MacNotes/MacNotes.csproj -f net10.0` 体验）在测试套件中通过 `MacTestSession.FromWindow(...)` 完整验证了文件夹切换、实时搜索、Markdown 编辑与预览、中英文及明暗/液态玻璃主题热切、独立多窗口弹出同步、无障碍树虚拟子节点以及离屏 Skia 渲染API 快照差分。
- **500 轮内存泄漏与压力验证套件（自 `V0.9-RC4` 引入）**：借助确定性无头会话持续执行 **500 轮**窗口与复杂控件树创建/挂载/释放、主题与语言反复切换、弹出层/抽屉高频开关、数据绑定与事件退订以及渲染API 缓存回收压力循环，同时校验每轮绘制状态栈严格平衡（`SaveDepth == 0`）与回收后的托管内存增量基线，守卫桌面应用长时间运行零内存泄漏、零句柄残留。

::: tip 在自己的项目中复用压力验证模式
编写高复用页面或高频弹窗时，可以直接参照仓库的 500 轮压力校验思路：在循环内反复用 `MacTestSession.Create(...)` 构造界面、触发交互、调用 `RenderToRecordingCanvas()` 后及时 `Dispose()`，配合 `GC.Collect()` 观察托管对象与事件订阅是否完整释放，提早在 CI 阶段拦住内存泄漏隐患。
:::

---

## 第二部分：内置 `F12` 开发者工具（`MacDevToolsOverlay`）

写复杂桌面界面时，经常需要在运行中直接查看“这个按钮的 `Bounds` 和 `Margin` 是多少？”、“当前键盘事件有没有被外层面板吃掉？”、“为什么这个列表滚动时整窗都标红重绘了？”或“屏幕阅读器看到的无障碍树长什么样？”。

自 **MacUI.Sharp `V0.9`** 起（当前 **`V1.0-BETA`**），框架将浏览器风格的内置开发者工具 **`MacDevToolsOverlay`** 直接集成到核心库 `MacUI.Sharp.Diagnostics` 中：它绘制于窗口最顶层（不破坏业务视觉树结构），提供类似 macOS 原生检视面板的停靠界面，并且**零反射实现**，即使在开启 `PublishAot=true` 的原生发布包里也照常可用。

### 2.1 三种零侵入启用方式

#### 方式 1：在 `MacAppBuilder` / `MacDesktopApp` 启动链中调用 `UseDevTools`

推荐用于应用主入口，可在启动时直接指定切换热键（默认 `MacKey.F12`）及详细选项：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Theme;

MacDesktopApp.Create()
    .UseTitle("My Studio App", "按 F12 打开内置开发者工具")
    .UseSize(1200, 760)
    .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
    .UseDevTools(MacKey.F12, options =>
    {
        options.ToggleModifiers = MacKeyModifiers.None; // 也可设为 Control | Shift
        options.DockPosition = MacDevToolsDockPosition.Right;
        options.PanelWidth = 380f;
        options.ShowPerformanceHud = true;
        options.ShowLayoutBounds = false;
        options.ShowDirtyRectHeatmap = false;
    })
    .UseContent(root => BuildWorkspace(root))
    .Run();
```

`MacDesktopApp` 同样提供了直通快捷入口 `MacDesktopApp.UseDevTools(MacKey.F12, configure)`，等价于 `MacDesktopApp.Create().UseDevTools(...)`。如果你希望只在调试版中开启，只需用 `#if DEBUG` 包裹 `.UseDevTools(MacKey.F12)` 即可。

#### 方式 2：在已有的 `MacWindowRoot` 上调用 `EnableDevTools`

适合自定义宿主、多窗口子窗或测试环境中按需动态挂载：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Diagnostics;

MacDevToolsOverlay devTools = root.EnableDevTools(MacKey.F12, options =>
{
    options.DockPosition = MacDevToolsDockPosition.Bottom;
    options.PanelWidth = 320f;
    options.MaxEventLogEntries = 200;
    options.MaxFrameSamples = 120;
});

// 如需启动后立即展开检查器面板（而非等待用户按下 F12）
devTools.Open();
```

#### 方式 3：在官方 Demo 与 `MacNotes` 中通过 `--devtools` 一键体验

官方 14 页双语示例程序 `samples/MacUI.Sharp.Demo` 与三栏笔记实战参考应用 `samples/MacNotes` 在交互模式下默认均已注册 `F12` 热键（运行后随时按 `F12` 开关），同时也支持 **`--devtools`** 命令行参数，启动即自动打开内置开发者工具（还可搭配 `--screenshot` 离屏导出带 DevTools 面板的 2x Retina 截图）：

```bash
# 启动官方 Demo 并立即展开内置 F12 开发者工具
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --devtools

# 在三栏笔记参考应用 MacNotes 中启动并立即展开内置 F12 开发者工具
dotnet run --project samples/MacNotes/MacNotes.csproj -f net10.0 -- --devtools

# 结合深色液态玻璃主题与性能监控浮窗
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --theme dark --style glass --devtools --show-hud

# 离屏导出带 DevTools 覆盖层的 2x Retina 预览截图
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --devtools --screenshot out/devtools-preview.png
```

#### `MacDevToolsOptions` 全量配置项

| 属性 | 类型 | 默认值 | 说明 |
| :--- | :--- | :---: | :--- |
| `ToggleKey` | `MacKey` | `MacKey.F12` | 开关 DevTools 主检查器面板的快捷键 |
| `ToggleModifiers` | `MacKeyModifiers` | `MacKeyModifiers.None` | 与 `ToggleKey` 配合的修饰键组合（如 `Control \| Shift`） |
| `DockPosition` | `MacDevToolsDockPosition` | `Right` | 主检查器面板停靠位置：`Right`（右侧）或 `Bottom`（底部） |
| `PanelWidth` | `float` | `360f` | 面板首选宽度（停靠于底部时表示高度），单位 DIP |
| `ShowPerformanceHud` | `bool` | `false` | 是否开启轻量浮动实时性能 HUD |
| `ShowLayoutBounds` | `bool` | `false` | 是否开启实时视觉树布局边界可视化线框 |
| `ShowDirtyRectHeatmap` | `bool` | `false` | 是否开启脏矩形局部重绘衰减热力图 |
| `MaxEventLogEntries` | `int` | `200` | 事件日志环形缓冲区保留的最大记录条数 |
| `MaxFrameSamples` | `int` | `120` | 性能帧采样环形缓冲区保留的最大帧样本数 |

---

### 2.2 五大交互式检查面板（`MacDevToolsTab`）

打开 `MacDevToolsOverlay` 后，顶部标签栏提供 5 个专职面板，覆盖界面结构、属性状态、交互事件、无障碍语义与渲染性能全链路：

| 标签页 (`MacDevToolsTab`) | 核心能力 | 典型排查问题 |
| :--- | :--- | :--- |
| **1. `VisualTree`（视觉树）** | 实时展示从 `MacWindowRoot` 出发的完整视觉树（涵盖 `TitleBar`、`Sidebar`、`Content`、`ActiveOverlay`、`FeedbackOverlay`、`PopupLayer` 及弹出层），支持节点折叠/展开与关键字过滤（匹配类型名、`Name`、`AutomationId`、无障碍名称），标注焦点与可见状态，选中节点同步高亮画布区域 | 检查弹窗/抽屉是否成功挂载、确认隐藏元素或重叠层级、定位控件实际归属的父容器 |
| **2. `Properties`（零反射属性检查器）** | 由 `MacDevToolsInspector.ExtractProperties` 驱动，**完全使用静态类型模式匹配（零反射、NativeAOT 安全）**，按 **Identity**、**Layout**、**State**、**Accessibility** 与 **Control** 五大分组展示当前选中控件的全部关键信息 | 核对 `Bounds` / `WindowBounds` / `DesiredSize` / `Margin` / `Padding` / `ZIndex`、`IsVisible` / `IsEnabled` / `Opacity`，以及具体控件内部状态（如 `MacTextField` 密码自动掩码与光标位、`MacDataGrid` 行列与过滤/排序、`MacVirtualListView` 实际渲染行数等） |
| **3. `Events`（实时事件日志）** | 依托有界环形缓冲 `MacDevToolsTelemetry.EventLog`（默认 `200` 条，无持续堆增长），实时记录 `PointerDown`、`KeyDown`、`TextInput`、`ImeComposition` 等事件的时间戳、源控件类型/名称、坐标/按键明细以及 `Handled` 消费标志 | 定位快捷键为何未触发、排查某层容器是否提前将 `e.Handled = true`、观察 IME 预编辑与上屏事件序列 |
| **4. `Accessibility`（无障碍树预览）** | 实时调用 `MacAccessibilityTreeBuilder`（`MacDevToolsInspector.BuildAccessibilityPreview`）展示完整无障碍节点树，**包含表格单元格、树节点、虚拟列表项、标签页、菜单项等虚拟子节点**，直接呈现 `MacAccessibilityRole`、无障碍名称、值、焦点与勾选/展开状态 | 在不开启 Windows 讲述人（Narrator）或 Linux Orca 屏幕阅读器的情况下，快速核对控件的无障碍角色与可读标签是否完整 |
| **5. `Performance`（性能遥测）** | 依托有界帧采样环形缓冲 `MacDevToolsTelemetry.FrameSamples`（默认 `120` 帧），实时呈现平均 FPS（`AverageFps`）、平均帧耗时（`AverageFrameTimeMs`）、**P95 长尾帧耗时（`P95FrameTimeMs`）**、每帧脏矩形数（`DirtyRectCount`）及托管堆内存（`ManagedMemoryBytes`），与 `MacWindowRoot.Telemetry` 深度联动 | 定位页面滚动掉帧、识别 P95 尖峰抖动、验证性能模式切换和局部重绘优化收益 |

---

### 2.3 四项实时可视化诊断叠加层

在 DevTools 工具栏中可随时一键开关 4 项画布叠加层，也可以在 `MacDevToolsOptions` 中预先启用（即使折叠主检查器面板，独立开启的诊断叠加层仍可持续显示）：

1. **交互式元素拾取器（Element Picker）**：
   - 开启后移动鼠标经过界面任意控件，画布上会实时绘制目标高亮边框与类型/尺寸浮标；
   - 左键点击即可锁定该控件，同时自动退出拾取模式，并在 **Visual Tree** 与 **Properties** 面板中定位到该元素，省去在深层树里逐级展开查找的麻烦。
2. **布局边界可视化（`ShowLayoutBounds`）**：
   - 在实时界面上叠绘视觉树元素的最终排列边界（`Bounds`），直观暴露多余外边距、文字被意外截断、容器未拉伸或重叠遮挡等排版问题。
3. **脏矩形重绘热力图（`ShowDirtyRectHeatmap`）**：
   - 实时捕获 `MacWindowRoot` 每次局部失效（`InvalidateVisual(dirtyBounds)`）或整窗失效区域，在 `MacDevToolsTelemetry` 中自动合并重叠脏矩形并累加命中次数（最多追踪 `48` 个活跃热区），随后在约 `0.9 秒` 内平滑衰减热力强度。
   - **最佳实践**：静止画面下整屏热力图应完全冷却透明；交互单个按钮或光标闪烁时，只有对应小区域短暂亮起并消退。如果某个小状态变更导致整张窗口持续泛红，说明有控件触发了不必要的全树失效，可立刻定位修复。
4. **实时性能 HUD（`ShowPerformanceHud`）**：
   - 在窗口角落叠绘轻量级性能监控浮卡，持续展示 FPS、帧耗时与脏区信息，适合在全屏调试动画、拖拽与大表格滚动时保留低干扰观测视图（也可与 [性能模式、帧率解锁与渲染优化](./performance-and-frame-rate.md) 中介绍的三档性能策略搭配验证）。

---

### 2.4 零反射诊断 API 与 NativeAOT / 无头测试联动

驱动 `MacDevToolsOverlay` 的静态检视器 **`MacDevToolsInspector`** 与遥测模型 **`MacDevToolsTelemetry`** 同样是公开 API（命名空间 `MacUI.Sharp.Diagnostics`），且 100% 零反射、兼容 NativeAOT 与裁剪。你可以在自动化测试、自定义调试页或崩溃诊断导出中直接复用它们：

```csharp
using System;
using System.Collections.Generic;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Headless;

using var session = MacTestSession.Create(BuildDashboardPage(), width: 1024f, height: 700f);

// 1. 零反射展平视觉树并按关键字搜索（匹配类型名、Name、AutomationId 或无障碍名称）
IReadOnlyList<MacDevToolsVisualNode> matchedNodes =
    MacDevToolsInspector.FlattenVisualTree(session.Root, searchFilter: "Button");

// 2. 零反射提取目标元素的五分组属性快照（Identity / Layout / State / Accessibility / Control）
if (matchedNodes.Count > 0)
{
    IReadOnlyList<MacDevToolsPropertyRow> rows =
        MacDevToolsInspector.ExtractProperties(matchedNodes[0].Element);
    foreach (MacDevToolsPropertyRow row in rows)
        Console.WriteLine($"[{row.Category}] {row.Name} = {row.Value}");
}

// 3. 获取包含虚拟子节点在内的无障碍树扁平预览
IReadOnlyList<MacDevToolsA11yRow> a11yRows =
    MacDevToolsInspector.BuildAccessibilityPreview(session.Root);
Console.WriteLine($"当前无障碍树总节点数（含虚拟子节点）：{a11yRows.Count}");

// 4. 在无头测试会话中直接开启并验证 F12 DevTools 覆盖层渲染
MacDevToolsOverlay devTools = session.Root.EnableDevTools(MacKey.F12, options =>
{
    options.ShowLayoutBounds = true;
    options.ShowDirtyRectHeatmap = true;
    options.ShowPerformanceHud = true;
});
devTools.Open();

var canvas = session.RenderToRecordingCanvas(); // 确认 DevTools 绘制同样严格平衡 SaveDepth == 0
byte[] devtoolsPng = session.RenderToPngBytes();
```

---

## 延伸阅读

- [快速上手指南（Getting Started）](./getting-started.md)
- [自定义控件与 `RecordingCanvas` 测试指南](../development/custom-controls.md)
- [API 稳定性、打包规范与多目标支持矩阵](../development/api-stability-and-packaging.md)
- [性能模式、帧率解锁与渲染优化](./performance-and-frame-rate.md)
- [桌面平台能力、NativeAOT 与脚手架](./v02-platform-and-dx.md)
- [统一快捷封装指南（`MacDesktopApp` / `MacApp` / `MacConfig`）](./unified-helpers.md)
- [核心架构与渲染API](../development/architecture.md)
