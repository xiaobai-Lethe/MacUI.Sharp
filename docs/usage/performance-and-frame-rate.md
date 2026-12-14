# 性能模式、帧率解锁与渲染优化

MacUI.Sharp 在保持 macOS Sequoia 与 macOS 26 液态玻璃（Liquid Glass）视觉质感的同时，针对桌面端最关心的 **静止待机耗电、高刷显示器流畅度、集成显卡 GPU 占用与显存控制** 做了系统级优化。自 **V0.6 系列（`V0.6-RC4`）** 起，框架进一步在文本排版/塑形缓存、Skia 图形资源缓存、图像内存治理、大文档视口裁剪与 BenchmarkDotNet 基准验证上完成了全链路性能工程升级。

你可以像切换主题一样，通过 **`MacConfig`** 或 **`MacApp.Create()`** 随时在三档性能模式与任意动画帧率策略之间切换，无需修改业务页面代码。

---

## 1. 三档性能模式（`MacPerformanceMode`）

框架内置三档全局性能配置，默认启用 **`Balanced`（智能均衡）**：

| 性能模式 | 适用场景 | 液态玻璃背景模糊 | 投影阴影策略 | 低频指示器刷新率 | GPU 显存缓存上限 | 闲置自动回收延迟 | 自动刷新上限 |
| :--- | :--- | :--- | :--- | :---: | :---: | :---: | :--- |
| **`HighQuality`（极致画质）** | 独显台式机、设计展示与视觉评审 | `1.0x` 全分辨率高斯模糊（含微噪点） | 完整实时高斯投影 | `60 FPS` | `96 MB` | `10 秒` | 跟随显示器原生刷新率 |
| **`Balanced`（智能均衡，默认）** | 绝大多数 Windows / Linux 桌面应用 | `0.5x` 半分辨率缓存模糊（约减少 4 倍片元开销） | `SkiaShadowBitmapCache` 预渲染 / 九宫格单贴图投影 | `30 FPS` | `48 MB` | `5 秒` | 跟随显示器原生刷新率 |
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
- **精确与九宫格阴影位图缓存（`SkiaShadowBitmapCache`）**：在 `Balanced` 模式下将外投影预渲染为有界 LRU 贴图，并支持九宫格（9-Slice）拉伸复用，同圆角/模糊规格的卡片与弹窗只需一次纹理绘制即可完成阴影渲染。
- **字体、渐变、路径与微噪点缓存（`SkiaFontCache` / `SkiaGradientShaderCache` / `SquirclePathCache` / `FrostedGrainShaderCache`）**：复用配置好的 `SKFont` 与行距度量、线性/径向渐变 `SKShader`、原点归一化 Apple Squircle 超椭圆 `SKPath` 以及按 DPI 分桶的 Perlin 微噪点 `SKShader`。
- **池化画布零分配（`SkiaSurfaceHost.BorrowCanvas`）**：复用 `SkiaMacCanvas` 及其内部 `SKPaint`、`SKPath`、`SKRoundRect` 临时缓冲，大幅减少 GC 压力。
- **闲置、最小化与帧边界自动回收（`PurgeIdleResources` / `TrimExpiredRetirements`）**：窗口持续静止超过当前性能模式的阈值（`10s` / `5s` / `2s`）或最小化时，自动释放 `GRContext` 中未锁定的临时纹理与着色器资源，并配合退场宽限队列按帧边界安全清理原生对象，压低后台常驻显存。

### 3.4 脏区与视口子树裁剪（`MacRenderCullContext`）

在每次 `RenderToCanvas` 中，`MacElement.Render` 会检查元素的膨胀包围盒是否与当前活跃裁剪区（局部脏矩形或 `MacScrollViewer` 视口）相交；不相交的子树会被直接跳过遍历，既不调用 `OnRender` 也不递归子节点。

---

## 4. V0.6 系列深度性能工程升级

面向国际化多语种排版、大文档浏览、高清图片画廊与高频矢量绘制等真实桌面负载，**V0.6 系列（`V0.6-RC4`）** 在底层 Skia 渲染API 与核心控件中落地了四项关键性能工程升级。

### 4.1 文本排版与 HarfBuzz 塑形缓存（`SkiaTextMeasurer` & `SkiaHarfBuzzTextShaper`）

文本测量、折行、光标定位与复杂脚本塑形是桌面 UI 中最容易成为 CPU 瓶颈的热路径。V0.6 对整个文本渲染API 链路进行了体系化缓存与算法优化：

- **宽度有效区间（Width-Validity）布局缓存（`SkiaTextMeasurer`）**：
  - `LayoutTextLinesCached` 按文本、字体句柄、字号与排版样式分桶，并为每条折行结果记录可复用的宽度有效区间 `[ValidMinWidth, ValidMaxWidth)`（默认上限 `512` 条目、`512K` UTF-16 字符预算，单段上限 `MaxCachedTextLength = 4096`；配套 `512` 条 `Measure` 缓存与 `1024` 条单行宽度缓存）。
  - 同一段落在 `Measure` 与 `DrawText` 之间、或窗口尺寸微调但仍落在有效宽度区间内时可直接命中缓存，无需重复折行；同时配合 `SkiaMacCanvas` 左对齐零预测量直出绘制，显著降低密集列表、表格与表单标签的每帧文本开销。
- **`O(N)` 增量段落折行**：
  - 纯 LTR 常规段落在 `WrapParagraph` 中走单遍前缀和快路径（`TryBuildSimplePrefixAdvances` + `WrapParagraphFromPrefixAdvances`，`.NET 8+` 复用 `ArrayPool<double>.Shared` 池化前缀数组），将词元与行宽计算降至 `O(1)` 切片，彻底消除长段落软折行的二次方耗时与缓存失效断崖。
- **`O(log N)` 光标字素簇二分查找**：
  - `SkiaTextMeasurer` 为每行维护有界 LRU 光标字素簇几何缓存（`LineCaretGeometry`，默认 `256` 条目 / `256K` 字符预算），在单调 LTR 与 BiDi/RTL 视觉 Run 上均通过 `O(log N)` 二分查找完成 `MeasurePrefixWidth` 与 `HitTestCaretIndex`，确保长行编辑器内光标移动、拖选高亮与鼠标命中测试保持亚毫秒响应。
- **`SkiaHarfBuzzTextShaper` 多级 LRU 缓存与 `HarfBuzzSharp.Buffer` 对象池**：
  - 按字体句柄缓存原生 HarfBuzz 塑形器（默认 `64`）、按文本与 OpenType 特性缓存 `MacTextShapingResult`（默认 `1024` 条目，单段上限 `512` 字符）以及租约保护的 `SKTextBlob`（默认 `512` 条目，单段上限 `256` 字符）。
  - 引入线程安全的原生 `HarfBuzzSharp.Buffer` 对象池（默认容量 `DefaultMaxPooledBuffers = 8`），复用原生塑形缓冲区以消除阿拉伯语/希伯来语 BiDi、印度语系、组合音符、ZWJ 彩色 Emoji 与代码连字场景下的高频原生分配。

### 4.2 Skia 图形资源缓存与动态 DPI 治理

- **九宫格阴影位图缓存（`SkiaShadowBitmapCache`）**：
  - 除精确尺寸阴影贴图外，新增 `TryAcquireNineSliceShadow` 九宫格（9-Slice）阴影缓存（精确表与九宫格表各自默认上限 `64` 条目、`32 MB` 像素预算，支持 `1.0x`–`3.0x` 按 `0.25x` 量化 HiDPI 栅格化与引用计数租约）。不同尺寸但圆角、模糊半径和扩散参数一致的卡片、弹窗与面板可共享同一紧凑九宫格图元，避免大尺寸阴影重复执行离屏高斯模糊或挤占显存。
- **渐变着色器 LRU 缓存（`SkiaGradientShaderCache`）**：
  - 通过 `SkiaResourceCaches.SharedGradientShaderCache` 提供 `TryAcquireLinear` / `TryAcquireRadial`（默认 `256` 条目，按 `0.5 DIP` 边界、`0.001` 几何步进与规范化色标建键），结合引用计数租约与退场宽限队列复用线性与径向渐变 `SKShader`，大幅减少高频重绘中的原生着色器创建与销毁。
- **零分配超椭圆路径构造（`SquirclePathBuilder.BuildInto`）**：
  - 新增原地写入接口 `SquirclePathBuilder.BuildInto(SKPath destination, ...)`，先执行 `Rewind()` 再直接向复用 `SKPath` 写入苹果 G2 连续曲率超椭圆曲线；默认平滑系数 `DefaultSmoothing = 0.6f` 走预计算单位常数快路径（零三角函数、零除法），与 `SquirclePathCache`（默认 `256` 条目）配合消除按钮、卡片与玻璃面板重绘时的临时 `SKPath` 分配。
- **342 个内置 `MacIconGlyph` 图标路径缓存**：
  - `MacGlyphPaths` 将全部 **342 个**内置苹果风格 `MacIconGlyph` 图标按需编译为规范化 `24×24` `MacVectorPath` 并进行无锁槽位缓存，同时复用 `SkiaMacCanvas` 内基于 `ConditionalWeakTable` 的原生 `SKPath` 缓存与实色画刷小缓存，使工具栏、侧边栏与密集列表图标绘制近乎零分配。
- **退场原生资源回收与动态 DPI 联动（`SkiaResourceCaches`）**：
  - **`SkiaResourceCaches.TrimExpiredRetirements()`**：采用无锁快路径定期回收 `SkiaBlurFilterCache`、`SkiaImageCache` 与 `SkiaGradientShaderCache` 中已过 `2000 ms` 宽限期的未持租约退场原生资源。`SkiaSurfaceHost` 会在 `Flush`（每 `60` 帧）及闲置清理时自动调用，业务层也可在内存紧张时显式调用 `SkiaResourceCaches.TrimAll()` 或 `SkiaResourceCaches.ClearAll()`。
  - **`SkiaResourceCaches.OnDpiScaleChanged(oldDpiScale, newDpiScale)`**：自动订阅 `MacConfig.DpiScaleChanged` 并与 `SkiaSurfaceHost.NotifyDpiScaleChanged` 联动；当窗口跨不同缩放比显示器拖拽或系统 DPI 变化 `>= 0.05` 时，自动清理受缩放比影响的阴影位图、字体度量、渐变着色器、文本排版与退场模糊缓存（同时不中断正在绘制中的活跃租约），保证跨屏切换画面始终锐利。

```csharp
using MacUI.Sharp.Skia;

// 查看关键缓存运行统计（便于集成到自定义诊断面板）
Console.WriteLine(
    $"TextLayout Hits={SkiaTextMeasurer.Shared.LayoutCacheHitCount}, " +
    $"HarfBuzz Hits={SkiaHarfBuzzTextShaper.Shared.CacheHitCount} (PooledBuffers={SkiaHarfBuzzTextShaper.Shared.PooledBufferCount}), " +
    $"NineSliceShadow Hits={SkiaShadowBitmapCache.Shared.NineSliceHitCount}, " +
    $"GradientShader Hits={SkiaResourceCaches.SharedGradientShaderCache.HitCount}, " +
    $"DpiInvalidations={SkiaResourceCaches.DpiInvalidationCount}");

// 场景切换或内存紧张时，安全回收所有已退场的原生缓存对象（不影响活跃租约）
SkiaResourceCaches.TrimExpiredRetirements();
```

### 4.3 图像内存治理与流式动图播放

面向图片画廊、素材库、表情选择器与长动图展示场景，V0.6 建立了从解码上限、字节预算到流式播放的完整图像内存治理体系：

- **192 MB 字节预算 LRU 图像缓存（`SkiaImageCache.MaxCacheBytes`）**：
  - `SkiaImageCache.Shared` 同时受条目上限（默认 `128`）与精确解码像素字节预算（`DefaultMaxCacheBytes = 192 MB`，允许最低配置至 `64 KiB`）双重约束，按真实 `Width × Height × 4` 字节计数淘汰最久未用资产。
  - 运行时调低 `SkiaImageCache.MaxCacheBytes` 会立即触发 `TrimToBudget()` 释放超额冷图片；可通过 `SkiaImageCache.CurrentCacheBytes` 与 `SkiaImageCache.CachedEntryCount` 实时监控占用。
- **编解码器级降采样解码（`MaxDecodeWidth` / `MaxDecodeHeight`）**：
  - 通过 `MacImageSource.FromFile` / `FromFileAsync` / `FromBytes` / `FromStreamAsync` / `WithMaxDecodeSize` 或 `MacImage.LoadFromFileAsync` / `LoadFromStreamAsync` 指定 `maxDecodeWidth` / `maxDecodeHeight` 后，`SkiaImageCache` 在解码阶段自动结合 EXIF 方向矫正与 `SKCodec.GetScaledDimensions` 执行等比降采样解码，避免将 4K/8K 原图完整解码进内存再缩小绘制。
- **恒定 `O(1)` 缓冲流式动图播放（GIF / Animated WebP / APNG）**：
  - `SkiaAnimatedImageDecoder` 实现 `IMacStreamingAnimatedImageDecoder`，通过 `SkiaStreamingAnimatedImage` 对 GIF、动态 WebP（`SKCodec`）与 APNG（纯 C# 块解析）执行按需逐帧解码，整个播放会话仅维护单张复用 premultiplied BGRA 画布缓冲（`O(width × height × 4)`，仅在遇到 `RestorePrevious` 处置方式时懒分配单份备份缓冲），彻底避免长动图整序列展开导致的百兆级内存暴涨。
  - `MacImage` 从视觉树卸载或调用 `DisposeStreamingSession()` 时会自动释放流式会话与复用缓冲，重新挂载后透明恢复播放。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;

// 1. 按应用体量自定义全局图像解码缓存预算（默认 192 MB）
SkiaImageCache.MaxCacheBytes = 128L * 1024L * 1024L; // 128 MB

// 2. 缩略图场景启用降采样解码，避免 4K 原图全分辨率驻留内存
var preview = new MacImage();
await preview.LoadFromFileAsync("photos/hero-8k.jpg", maxDecodeWidth: 640, maxDecodeHeight: 360);

// 3. 也可在构造已有数据源时附加最大解码尺寸约束（0 表示该轴不限制）
MacImageSource thumbnailSource = MacImageSource
    .FromFile("photos/banner.webp")
    .WithMaxDecodeSize(maxWidth: 800, maxHeight: 0);
```

### 4.4 大文档视口裁剪与布局缓存（`MacTextArea` & `MacMarkdownView`）

对于包含数千至上万行内容的代码/文档编辑器与长篇技术手册页面，重复全量折行与离屏块绘制是主要卡顿来源。V0.6 为两大文档级控件引入了缓存布局与视口裁剪：

- **`MacTextArea` 折行布局缓存与可见行窗口裁剪**：
  - 按文本版本、量化宽度、字体/字距/OpenType/排版模式与折行配置缓存 `CachedWrappedLayout` 快照（提供只读诊断属性 `CachedLayoutRebuildCount`，纯滚动、悬停与选区更新期间保持零重建）。
  - 绘制阶段通过 `FindVisibleLineRange`（等行高 `O(1)` 估算定位 + 二分查找兜底）精确求出与当前滚动视口相交的 `[firstVisible, lastVisible]` 视觉行区间，只渲染视口内的行号、选区背景、文本行与光标。
- **`MacMarkdownView` 块级布局缓存与 `O(log N)` 视口裁剪**：
  - `EnsureLayoutCache` 按文档内容、量化宽度与排版样式构建并缓存完整的块级及行内富文本布局（`DocumentLayoutCache`，提供只读诊断属性 `LayoutRebuildCount`），滚动、悬停与超链接命中测试均 `O(1)` 复用缓存。
  - `RenderCachedDocument` 结合 `MacRenderCullContext.ActiveClipRect` 与 `FindFirstBlockEndingAtOrAfter` 二分查找快速跳过视口上方不可见块，并在块顶超出视口底边界时提前终止遍历（长列表项与链接命中测试同样使用二分索引），让长篇 Markdown 文档保持稳定高刷滚动。

---

## 5. 实时性能遥测与 Demo 性能浮窗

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

## 6. 运行 BenchmarkDotNet 性能基准套件

**V0.6-RC4** 新增独立性能基准工程 **`benchmarks/MacUI.Sharp.Benchmarks`**，基于 BenchmarkDotNet 对核心热路径进行可复现的吞吐量、延迟分布与托管堆内存分配量化评估，覆盖以下基准维度：

- **文本排版与 BiDi 双向布局（Text Layout & BiDi）**：长段落 `O(N)` 折行、宽度有效区间缓存命中、光标字素簇 `O(log N)` 定位与 HarfBuzz 复杂脚本塑形；
- **液态玻璃与矢量 / SVG / PDF 渲染API（Liquid Glass & Vector / SVG / PDF）**：超椭圆路径构造、九宫格阴影/渐变缓存、图标路径复用、SVG 解析渲染与快照/PDF 离屏导出；
- **10 万行 DataGrid 与动画（100k DataGrid & Animations）**：大数据量虚拟化表格滚动、弹簧动画步进与脏区/视口裁剪开销。

### 快速冒烟模式（`--smoke`）

在本地修改渲染API 或 CI 回归检查时，可先以 `--smoke` 模式秒级验证全部基准用例能够正确执行且无功能异常：

```bash
dotnet run -c Release --project benchmarks/MacUI.Sharp.Benchmarks -- --smoke
```

### 完整 BenchmarkDotNet 模式

需要获取精确的统计均值、百分位耗时与 GC 分配报告时，请始终在 **`Release`** 配置下运行完整 BenchmarkDotNet 套件：

```bash
# 运行完整 BenchmarkDotNet 基准套件
dotnet run -c Release --project benchmarks/MacUI.Sharp.Benchmarks

# 结合标准 BenchmarkDotNet 参数仅运行指定分组（示例：筛选文本相关基准）
dotnet run -c Release --project benchmarks/MacUI.Sharp.Benchmarks -- --filter "*Text*"
```

::: tip 基准测试建议
运行完整 BenchmarkDotNet 模式前建议关闭高负载后台程序并接入电源；如需快速确认优化方向，可先用 `--filter` 聚焦单个热路径基准，再在代码冻结前跑通全量基准与 `--smoke` 验证。
:::

---

## 延伸阅读

- [统一快捷封装指南（`MacApp` 与 `MacConfig`）](./unified-helpers.md)
- [核心架构与渲染API](../development/architecture.md)
- [平台后端与 GPU 自动降级深度解析](../development/platform-backends.md)
- [主题系统与 Liquid Glass 材质指南](./theming-and-liquid-glass.md)
