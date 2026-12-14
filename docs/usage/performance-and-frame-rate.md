# 性能模式、帧率解锁与渲染优化

MacUI.Sharp 在保持 macOS Sequoia 与 macOS 26 液态玻璃（Liquid Glass）视觉质感的同时，针对桌面端最关心的 **静止待机耗电、高刷显示器流畅度、集成显卡 GPU 占用与显存控制** 做了系统级优化。

你可以像切换主题一样，通过 **`MacConfig`** 或 **`MacApp.Create()`** 随时在三档性能模式与任意动画帧率策略之间切换，无需修改业务页面代码。

---

## 1. 三档性能模式（`MacPerformanceMode`）

框架内置三档全局性能配置，默认启用 **`Balanced`（智能均衡）**：

| 性能模式 | 适用场景 | 液态玻璃背景模糊 | 投影阴影策略 | 低频指示器刷新率 | GPU 显存缓存上限 | 闲置自动回收延迟 | 自动刷新上限 |
| :--- | :--- | :--- | :--- | :---: | :---: | :---: | :--- |
| **`HighQuality`（极致画质）** | 独显台式机、设计展示与视觉评审 | `1.0x` 全分辨率高斯模糊（含微噪点） | 完整实时高斯投影 | `60 FPS` | `96 MB` | `10 秒` | 跟随显示器原生刷新率 |
| **`Balanced`（智能均衡，默认）** | 绝大多数 Windows / Linux 桌面应用 | `0.5x` 半分辨率缓存模糊（约减少 4 倍片元开销） | `SkiaShadowBitmapCache` 预渲染单贴图投影 | `30 FPS` | `48 MB` | `5 秒` | 跟随显示器原生刷新率 |
| **`PowerSaver`（极致省电）** | 核显笔记本电池模式、远程桌面、老旧设备 | 轻量半透明磨砂色调（跳过多遍高斯模糊） | 快速无模糊双层阴影 | `20 FPS` | `24 MB` | `2 秒` | 自动模式封顶 `60 Hz`（手动解锁/自定义除外） |

> 无论处于哪一档模式，**交互式过渡动画（页面切换、弹簧拖动、平滑滚动）始终以目标刷新率流畅运行**；“低频指示器刷新率”仅对不确定进度条、骨架屏等后台持续指示器生效，避免后台小组件白白拉高 GPU 频率。

### 启动时配置（`MacAppBuilder`）

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;

MacApp.Create()
    .UseTitle("My Studio App")
    .UsePerformanceMode(MacPerformanceMode.Balanced) // HighQuality / Balanced / PowerSaver
    .UseContent(root => BuildMainPage(root))
    .Run();
```

### 运行时热切换（`MacConfig`）

修改 `MacConfig.PerformanceMode` 会自动同步到全部已挂载窗口（实现 `IPerformanceWindowCapability` 的 Win32 / Linux 窗口及其 GPU `GRContext` 资源上限），并立即触发整窗重绘：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;

// 切换性能模式
MacConfig.PerformanceMode = MacPerformanceMode.PowerSaver;
// 或调用方法形式
MacConfig.SetPerformanceMode(MacPerformanceMode.HighQuality);

// 监听全局性能模式变更
MacConfig.PerformanceModeChanged += mode =>
{
    Console.WriteLine($"当前性能模式已切换为：{mode}");
};
```

---

## 2. 自由调节动画帧率与无上限解锁（`MacFrameRateLimitMode`）

现代桌面显示器涵盖了 60 Hz、120 Hz、144 Hz、165 Hz、240 Hz 乃至 360 Hz+。MacUI.Sharp 将帧率策略独立于性能模式管理，支持三种模式：

| 帧率模式 (`MacFrameRateLimitMode`) | 行为说明 | GPU VSync 行为 |
| :--- | :--- | :--- |
| **`AutoVSync`（默认）** | 自动探测并同步显示器原生刷新率（`PowerSaver` 下超过 60 Hz 时自动限 60 Hz） | 开启 VSync（与显示器同步防撕裂） |
| **`FixedCap`（自定义上限）** | 按 `TargetFps` 精确限制动画帧率，支持 **`15` 到 `10000` FPS** 任意整数（如 `60`、`120`、`144`、`240`、`360`） | 目标帧率与显示器原生 Hz 一致时开启，否则自动关闭以避免被系统锁死在低刷 |
| **`Unlimited`（解锁无上限）** | 彻底取消人为帧间隔限制，动画期间以硬件最大吞吐渲染 | 自动动态关闭 VSync（`eglSwapInterval(0)` / `wglSwapIntervalEXT(0)` / `glXSwapIntervalEXT(0)`） |

::: tip 静止画面始终以 0 FPS 休眠
即使开启 **`Unlimited`（解锁无上限）** 或设置 **`360 FPS`**，这**仅在动画、过渡或滚动期间生效**。一旦所有动画收敛且没有视觉失效，窗口会立即回落到 **0 FPS 事件阻塞休眠**，待机 CPU 与 GPU 占用依然趋近于 0%。
:::

### 启动时配置帧率策略

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;

// 方式 A：固定 144 FPS（正值自动切换为 FixedCap；<= 0 恢复 AutoVSync）
MacApp.Create()
    .UsePerformanceMode(MacPerformanceMode.Balanced)
    .UseTargetFps(144)
    .UseContent(root => BuildMainPage(root))
    .Run();

// 方式 B：完全解锁动画帧率（自动关闭 VSync）
MacApp.Create()
    .UsePerformanceMode(MacPerformanceMode.HighQuality)
    .UseUnlimitedFrameRate(true)
    .UseContent(root => BuildMainPage(root))
    .Run();

// 方式 C：显式指定 FrameRateMode 与 TargetFps
MacApp.Create()
    .UseFrameRateMode(MacFrameRateLimitMode.FixedCap, targetFps: 240)
    .UseContent(root => BuildMainPage(root))
    .Run();
```

### 运行时动态调整与解锁

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;

// 1. 设为 240 FPS 固定上限
MacConfig.TargetFps = 240;

// 2. 一键解锁 / 恢复帧率限制（等价于在 Unlimited 与先前策略间切换）
MacConfig.UnlockFrameRate = true;

// 3. 一步显式设置策略和上限
MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.AutoVSync, targetFps: 0);
MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.FixedCap, targetFps: 360);
MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.Unlimited, targetFps: 0);

// 4. 订阅全局帧率策略变更
MacConfig.FrameRatePolicyChanged += (mode, fps) =>
{
    Console.WriteLine($"帧率策略：{mode}，目标上限：{fps}");
};
```

---

## 3. 底层渲染API与省电机制解析

为了让液态玻璃界面在常规核显与笔记本上也能保持极低负载，框架从平台事件循环、GPU 表面宿主到 Skia 绘制缓存进行了端到端协同优化：

```mermaid
flowchart LR
    Event["输入事件 / 动画状态"] --> Wake{"GetNextAnimationWakeDelaySeconds()"}
    Wake -->|"null (完全静止)"| Sleep["内核级阻塞休眠<br/>0 FPS · ~0% CPU/GPU"]
    Wake -->|"正数延迟 (光标/转环/Toast)"| Timed["精准定时唤醒<br/>按需小间隔重绘"]
    Wake -->|"0.0 (过渡/弹簧/滚动)"| Pace["按 FrameRateMode 节拍绘制<br/>AutoVSync / FixedCap / Unlimited"]
    Timed --> Dirty["MacDirtyRectTracker 脏区合并<br/>+ MacRenderCullContext 子树裁剪"]
    Pace --> Dirty
    Dirty --> Layer["SkiaSurfaceHost 持久 GPU 离屏保留层<br/>局部裁剪重绘（零多缓冲闪烁）"]
    Layer --> Blit["单次硬件 Blit → SwapChain 呈现<br/>闲置超时自动 PurgeIdleResources()"]
```

### 3.1 持久 GPU 离屏保留层与无闪烁局部重绘

传统多缓冲 OpenGL / ANGLE 交换链在每次 `SwapBuffers` 后会轮换前后缓冲区，若直接只重绘局部脏矩形容易导致 A/B 帧缓冲旧像素交替闪烁。

MacUI.Sharp 在 `SkiaSurfaceHost`（配合 `IRetainedSurfaceCapability`）中引入了 **持久 GPU 离屏保留层（Retained GPU Offscreen Layer）**：

- **像素跨帧持久保留**：GPU 后端在显存中维护一块与窗口物理像素等大的持久离屏 `SKSurface`。
- **局部裁剪重绘**：例如输入框光标闪烁、12 Hz 旋转加载环或单个按钮悬停时，`MacWindowRoot` 通过 `MacDirtyRectTracker` 仅在膨胀后的脏矩形内执行绘制，像素填充面积通常低于整窗的 `1%–5%`。
- **单次硬件 Blit 提交**：帧末通过 GPU 显存内零拷贝/单次四边形 Blit 将完整保留层提交到交换链，兼具 **零闪烁稳定性** 与 **局部重绘省电效率**。

### 3.2 事件驱动精准唤醒（0% 待机占用）

仅靠布尔值 `HasActiveAnimation` 容易让低频组件（如 `530 ms` 闪烁的文本光标、`12 Hz` 的 `MacProgressRing` 或几秒后消失的 Toast 计时器）被迫拉起 `60–240 FPS` 的高频循环。

框架在 `MacElement` 上引入了零分配的 **`GetNextAnimationWakeDelaySeconds()`** 协议：

- 返回 **`0.0`**：需要连续满帧渲染（例如页面过渡、RK4 弹簧动画、滚轮惯性阻尼）。
- 返回 **`> 0.0`（秒）**：仅在指定延迟后唤醒一次（例如光标闪烁、12 Hz 旋转指示器、低频进度条、Toast 自动隐藏）。
- 返回 **`null`**：当前元素完全静止；当整棵树都返回 `null` 且无视觉脏区时，Win32 / Linux 消息循环进入零占用的系统事件休眠。

### 3.3 液态玻璃半分辨率模糊与多级 Skia 资源缓存

在 `MacUI.Sharp.Skia` 中，绘制热路径全面消除了每帧原生对象重复创建：

- **半分辨率背景模糊（`SkiaBlurFilterCache`）**：在默认的 `Balanced` 模式下，Liquid Glass 背景高斯模糊先将背景区域降采样至 `0.5x` 再执行模糊并复用缓存的量化 `SKImageFilter`，在肉眼几乎无损的前提下将片元着色负载降至约 `1/4`；`PowerSaver` 则进一步跳过多遍模糊改用轻量磨砂层。
- **阴影位图缓存（`SkiaShadowBitmapCache`）**：在 `Balanced` 模式下将外投影预渲染并按尺寸/圆角/模糊参数做有界 LRU 缓存，后续同规格卡片与弹窗只需一次纹理贴图即可完成阴影绘制。
- **字体与路径缓存（`SkiaFontCache` / `SquirclePathCache` / `FrostedGrainShaderCache`）**：缓存配置好的 `SKFont` 与行距度量、原点归一化 Apple Squircle 超椭圆 `SKPath` 以及全局共享的 Perlin 微噪点 `SKShader`。
- **池化画布零分配（`SkiaSurfaceHost.BorrowCanvas`）**：复用 `SkiaMacCanvas` 及其内部 `SKPaint`、`SKPath`、`SKRoundRect` 临时缓冲，大幅减少 GC 压力。
- **闲置与最小化自动释放显存（`PurgeIdleResources`）**：窗口持续静止超过当前性能模式的阈值（`10s` / `5s` / `2s`）或最小化时，自动释放 `GRContext` 中未锁定的临时纹理与着色器资源，压低后台常驻显存。

### 3.4 脏区与视口子树裁剪（`MacRenderCullContext`）

在每次 `RenderToCanvas` 中，`MacElement.Render` 会检查元素的膨胀包围盒是否与当前活跃裁剪区（局部脏矩形或 `MacScrollViewer` 视口）相交；不相交的子树会被直接跳过遍历，既不调用 `OnRender` 也不递归子节点。

---

## 4. 实时性能遥测与 Demo 性能浮窗

每个 `MacWindowRoot` 在每帧结束时都会零分配更新 **`root.Telemetry`**（`MacFrameTelemetry` 结构），方便业务系统接入自己的诊断面板或日志：

```csharp
using MacUI.Sharp.Core;

MacFrameTelemetry t = windowRoot.Telemetry;
Console.WriteLine(
    $"FPS={t.Fps:0.0}, CPU={t.LastFrameCpuMs:0.00}ms (Avg {t.AverageFrameCpuMs:0.00}ms), " +
    $"Partial={t.LastFrameWasPartialRepaint} ({t.PartialRepaintRatio * 100f:0}%), " +
    $"Dirty={t.LastDirtyAreaPercent:0.0}%, Culled={t.CulledElementCount}, " +
    $"GPU Layer={t.RetainedGpuLayerActive}, VRAM={t.GpuResourceCacheMegabytes:0.0}MB ({t.ActiveBackend})");
```

### 在官方 Demo 中直观体验

1. 启动 `samples/MacUI.Sharp.Demo`，点击标题栏右上角 **「设置 / Settings」** 打开右侧抽屉，顶部即可直接调节：
   - **性能模式**：极致画质 / 智能均衡 / 极致省电（附实时中文/英文说明）；
   - **动画帧率上限**：自动（跟随显示器 VSync）、60 / 120 / 144 / 240 / 360 FPS、或解锁无上限（关闭 VSync）；
   - **实时性能监控浮窗（Performance HUD）**：默认关闭，打开后在右下角显示轻量级遥测浮窗（不使用背景模糊、自身绝不触发主动重绘或唤醒，且鼠标点击完全穿透）。
2. 也可以通过命令行参数直接启动或离屏对比三档画质与浮窗：

```bash
# 交互模式：以均衡模式 + 144 FPS 上限 + 开启右下角性能监控浮窗启动
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --perf-mode balanced --fps 144 --show-hud

# 交互模式：解锁动画无上限帧率（关闭 VSync）体验最高帧吞吐
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --perf-mode high --fps unlimited --show-hud

# 离屏 2x Retina 截图对比三档性能模式并展示 HUD 浮窗
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --perf-mode high --show-hud --screenshot out/perf-high.png
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --perf-mode balanced --show-hud --screenshot out/perf-balanced.png
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --perf-mode powersaver --show-hud --screenshot out/perf-powersaver.png
```

---

## 延伸阅读

- [统一快捷封装指南（`MacApp` 与 `MacConfig`）](./unified-helpers.md)
- [核心架构与渲染API](../development/architecture.md)
- [平台后端与 GPU 自动降级深度解析](../development/platform-backends.md)
- [主题系统与 Liquid Glass 材质指南](./theming-and-liquid-glass.md)
