# MacUI.Sharp 架构设计指南

本文介绍 **MacUI.Sharp（V0.5-RC）** 的整体分层设计、可视化元素树与两阶段布局流程、`IMacCanvas` 渲染抽象、`.NET Framework 4.8` 及 `.NET 8–11` 多目标编译与 NativeAOT / Trimming 方案，以及仓库目录结构。

---

## 1. 分层架构总览

MacUI.Sharp 采用单向依赖的分层结构，将 **控件逻辑与视觉主题**、**SkiaSharp 绘制实现** 和 **操作系统窗口宿主** 分离，使核心库在没有桌面窗口和 GPU 的 CI 环境中也能独立完成布局和绘制测试。

```mermaid
flowchart TB
    App["应用层 / 官方示例程序<br/>(MacUI.Sharp.Demo · 14 页 / 125 控件)"]

    subgraph Core["核心 UI 框架层 (MacUI.Sharp)"]
        Controls["MacUI.Sharp.Controls<br/>125 个仿 macOS 控件 + 342 矢量图标 (MacIconCatalog) + MacForm"]
        Layout["MacUI.Sharp.Layout &amp; Input &amp; Overlay<br/>Stack / Grid / Dock / SplitView / Scroll / PopupLayer / IOsPopupWindow / DragDrop / Focus"]
        Element["MacUI.Sharp.Core &amp; Binding &amp; Data<br/>MacElement 生命周期/RenderTransform/ZIndex / ICommand/MacBindingScope/INotifyDataErrorInfo / 虚拟化"]
        Design["MacUI.Sharp.Design / Theme / Animation / Localization<br/>OKLCH 色彩 / Classic &amp; Liquid Glass / 弹簧物理 / MacLocalization"]
        Abs["MacUI.Sharp.Abstractions &amp; Primitives<br/>IMacCanvas / IMacTextMeasurer / IRichClipboard / IAdvancedWindowCapability / MacScreen / RenderBackend"]
        Graphics["MacUI.Sharp.Graphics<br/>RecordingCanvas (无头断言画布)"]
    end

    subgraph Skia["矢量与光栅渲染层 (MacUI.Sharp.Skia)"]
        SkiaCanvas["SkiaMacCanvas &amp; SkiaTextMeasurer<br/>SquirclePathCache / FrostedGrainShaderCache / SkiaTypefaceCache / SkiaImageCache / HarfBuzz"]
        SkiaHost["SkiaSurfaceHost &amp; MacGenieEffectRenderer &amp; SkiaSnapshotExporter<br/>持久 GPU 离屏层 (GRContext) &amp; CPU 软件位图 / Genie 网格光栅化 / PNG 导出"]
    end

    subgraph Platform["原生桌面宿主层 (MacUI.Sharp.Desktop 一键聚合)"]
        Win32["MacUI.Sharp.Win32<br/>无边框窗口 / Imm32 IME / OLE DragDrop / Win32TrayIcon / IOsPopupWindow / Win32GenieAnimator<br/>ANGLE EGL(D3D11) → WGL → Vulkan → DIBSection"]
        Linux["MacUI.Sharp.Linux<br/>X11 &amp; 原生 Wayland (xdg_toplevel/wl_seat) / XDG Portal / Xdnd / XIM / LinuxTrayIcon / X11GenieAnimator<br/>WaylandEgl/Shm · EGL → GLX → Vulkan → XPutImage"]
    end

    App --> Controls
    App --> Win32
    App --> Linux
    Controls --> Layout
    Controls --> Element
    Controls --> Design
    Layout --> Element
    Element --> Abs
    Graphics --> Abs
    SkiaCanvas --> Abs
    SkiaHost --> SkiaCanvas
    Win32 --> SkiaHost
    Win32 --> Abs
    Linux --> SkiaHost
    Linux --> Abs
```

### 解决方案模块与依赖关系

| 项目 | 程序集名 | 职责 | 项目依赖 | 主要 NuGet 依赖 |
| :--- | :--- | :--- | :--- | :--- |
| `src/MacUI.Sharp.Desktop` | `MacUI.Sharp.Desktop` | **一键桌面聚合包（Metapackage）**，将 Core、Skia 渲染API 与 Windows / Linux 桌面后端打包为单一入口，推荐桌面应用直接安装 | `MacUI.Sharp`, `MacUI.Sharp.Skia`, `MacUI.Sharp.Win32`, `MacUI.Sharp.Linux` | 传递聚合上述 4 个包 |
| `src/MacUI.Sharp` | `MacUI.Sharp` | 几何原语、OKLCH 色彩、主题系统、多语言 `MacLocalization`、弹簧动画、脏标志可视化树（生命周期/`RenderTransform`/`ZIndex`）、布局、输入隧道/冒泡路由、`MacDragDropManager`、`IRichClipboard`、`MacScreen`、`IAdvancedWindowCapability`、`IOsPopupWindow`、**125 个控件**、**342 个内置矢量图标（`MacIconGlyph` / `MacIconCatalog`）**、完整 `ICommand` / `INotifyDataErrorInfo` / `MacForm` 与 `RecordingCanvas` | 无（纯托管零原生依赖） | `net48` 下仅编译期引用 `Microsoft.NETFramework.ReferenceAssemblies.net48` |
| `src/MacUI.Sharp.Skia` | `MacUI.Sharp.Skia` | `IMacCanvas` 的 SkiaSharp 渲染API实现、`SkiaTextMeasurer`、HarfBuzz 复杂塑形、`SquirclePathCache`、`FrostedGrainShaderCache`、`SkiaTypefaceCache`、`SkiaImageCache`、`MacGenieEffectRenderer`、持久 GPU 离屏宿主与 PNG 快照导出 | `MacUI.Sharp` | `SkiaSharp` + `SkiaSharp.HarfBuzz` + Win32/Linux NativeAssets |
| `src/MacUI.Sharp.Win32` | `MacUI.Sharp.Win32` | Windows 原生窗口循环（按需休眠）、`WM_NCCALCSIZE` / `WM_NCHITTEST` 无边框自绘、`Imm32` IME 候选跟随、AOT OLE `IDropTarget`/`DoDragDrop`、`IRichClipboard`、`IAdvancedWindowCapability`、`IOsPopupWindow`、`Win32TrayIcon`、`Win32GenieAnimator`、Per-Monitor V2 DPI、ANGLE/WGL/Vulkan/DIBSection 呈现器 | `MacUI.Sharp`, `MacUI.Sharp.Skia` | `Avalonia.Angle.Windows.Natives` |
| `src/MacUI.Sharp.Linux` | `MacUI.Sharp.Linux` | Linux X11 与真实原生 Wayland（`wl_compositor`/`xdg_toplevel`/`wl_shm`/`wl_egl_window`/`wl_seat`）事件循环、XDG Desktop Portal 文件框、实时 Xdnd 拖拽、XEmbed/SNI `LinuxTrayIcon`、`XIM` UTF-8 IME、`X11GenieAnimator`、WaylandEgl/Shm 与 EGL/GLX/Vulkan/XPutImage 呈现器 | `MacUI.Sharp`, `MacUI.Sharp.Skia` | 系统原生 `libX11` / `libwayland-client` / `libEGL` / `libGL` |
| `samples/MacUI.Sharp.Demo` | `MacUI.Sharp.Demo` | 14 页中英文交互式示例程序（展示全部 125 个控件与 342 图标，支持 `--lang`、`--genie`、`--screenshot-all` 与 `--screenshot-genie`） | 上述核心项目 | 继承自项目引用 |
| `tests/MacUI.Sharp.Tests` | `MacUI.Sharp.Tests` | 覆盖 `.NET Framework 4.8` 及 `.NET 8–11` 全 5 个目标框架的自动化单元测试套件，涵盖色彩、排版、字体测量、脏标志布局、变换与命中、过渡动画、虚拟化、全部 125 个控件、图标库、拖拽与表单校验、Genie 网格、Skia 缓存与平台回归 | 上述核心项目 | `xunit.v3.mtp-v1` (Microsoft Testing Platform) |

---

## 2. 可视化树与两阶段布局管线

MacUI.Sharp 的所有可见控件和容器均继承自 `MacUI.Sharp.Core.MacElement`，采用与 WPF / Avalonia 同源但更轻量的 **两阶段布局模型（Measure → Arrange → Render）**，并全部使用设备无关像素（DIP，`float`）作为逻辑坐标单位。

```mermaid
flowchart LR
    A["1. Measure(availableSize)<br/>自顶向下传递约束<br/>自底向上汇总 DesiredSize"] --> B["2. Arrange(finalRect)<br/>父容器分配绝对 Bounds<br/>子元素完成内部排布"]
    B --> C["3. AnimationClock.Tick(dt)<br/>推进 SpringAnimation 与缓动状态"]
    C --> D["4. Render(IMacCanvas)<br/>裁剪与分层绘制背景/阴影/毛玻璃/文本"]
    D --> E["5. Present(ISurfacePresenter)<br/>按 DPI 缩放提交 GPU/CPU 帧缓冲"]
```

### 2.1 元素树核心职责

1. **主题继承（`EffectiveTheme`）**：`MacElement` 支持节点级覆写 `LocalTheme`（亦可通过链式扩展 `.WithTheme(...)` 设置），未显式指定时沿 `Parent` 链向上查找，直至 `MacWindowRoot` 提供的全局主题（默认 `MacTheme.Light()`）。切换浅色/深色、Classic/Liquid Glass 或 8 种苹果强调色时，整棵树立即生效，无需手动逐个遍历重绑样式。
2. **保留式脏标志两阶段布局（`IsMeasureDirty` / `IsArrangeDirty`）**：
   - 每个 `MacElement` 维护独立的 `IsMeasureDirty` 与 `IsArrangeDirty` 脏标志以及上次约束缓存（`_lastMeasureAvailable` / `_lastArrangeRect`）。
   - `Measure(MacSize availableSize)`：当 `!IsMeasureDirty && _hasMeasured && ApproximatelySize(_lastMeasureAvailable, availableSize)` 时直接 O(1) 返回缓存的 `DesiredSize`，跳过整个子树的重复测量；否则扣除 `Margin`、应用显式 `Width/Height/Min/Max` 约束后调用 `MeasureOverride`，并自动置位 `IsArrangeDirty = true`。
   - `Arrange(MacRect finalRect)`：当 `!IsArrangeDirty && _hasArranged && ApproximatelyRect(_lastArrangeRect, finalRect)` 时直接短路跳过，否则调用 `ArrangeOverride` 更新最终 `Bounds`。
   - 调用 `InvalidateMeasure()` / `InvalidateArrange()` 会精确沿祖先链传播脏标志至 `MacWindowRoot`，保证仅受影响的分支重新布局。
3. **视觉树生命周期、对齐 / `ZIndex` 与 2D `RenderTransform`**：
   - `MacElement` 提供 `AttachedToVisualTree` / `DetachedFromVisualTree` 生命周期回调与事件，并在布局阶段支持水平/垂直对齐（`HorizontalAlignment` / `VerticalAlignment`）；
   - 渲染与命中测试均遵循 `ZIndex` 层级排序，并对设置了 2D `RenderTransform` 的节点自动执行正向变换绘制与逆矩阵精确命中换算。
4. **命中测试、输入路由（含隧道/冒泡）、Popup 焦点闭环与 IME 光标同步**：
   - `HitTest(MacPoint point)` 按 `ZIndex` 与逆序遍历 `Children`，尊重 `IsVisible`、`IsHitTestVisible` 与 2D 逆变换；`MacPopupLayer`、独立 OS 顶层弹窗（`IOsPopupWindow`）与 `MacAlertDialog` / `MacSheet` 模态遮罩自然拦截底层交互，并在关闭 Popup 后自动恢复打开前的键盘焦点。
   - `PointerRouter` 统一管理指针悬停（`PointerEntered` / `PointerExited`）、按下捕获与丢失恢复（`OnPointerCaptureLost`）、应用内拖拽（`MacDragDropManager`）以及光标形态（`MacCursorType`）向上传播至 `IPlatformWindow.SetCursor`。
   - `FocusManager` 维护可聚焦控件集合、键盘事件隧道与冒泡路由（`OnPreviewKeyDown` → `OnKeyDown`）及 `Tab` / `Shift+Tab` 焦点循环，配合 `MacScrollViewer.ScrollIntoView` 自动滚入可视区，并在焦点或文本光标变更时通过 `MacWindowRoot.SyncImeCaretRect()` 实时同步系统 IME 输入法候选窗位置。
5. **事件驱动按需唤醒（`RenderOnDemand`）、脏区局部重绘与子树裁剪**：
   - `MacPlatformOptions.RenderOnDemand` 默认启用（`true`）。除了 `MacWindowRoot.HasPendingRender` 外，元素树还通过零分配的 **`MacElement.GetNextAnimationWakeDelaySeconds()`** 向平台宿主精确汇报下次唤醒延迟：`0.0` 表示连续满帧动画（如页面过渡、弹簧拖动、平滑滚动），正秒数表示低频事件唤醒（如 `530 ms` 光标闪烁、`12 Hz` 旋转加载环或 Toast 倒计时），`null` 表示完全静止。
   - 当全部节点均静止且无视觉脏区时，宿主平台停止无效重绘并进入内核级阻塞休眠（Win32 `MsgWaitForMultipleObjects` / Linux `TryWaitForDisplayEvent`），待机 CPU 与 GPU 占用趋近于 0%；即便在 `MacFrameRateLimitMode.Unlimited` 解锁动画帧率模式下，静止画面依然立刻回落至 0 FPS 休眠。
   - 绘制时，`MacDirtyRectTracker` 将局部脏矩形合并，配合 `SkiaSurfaceHost` 的**持久 GPU 离屏保留层（Retained GPU Offscreen Layer）**完成无闪烁局部重绘；`MacRenderCullContext` 自动裁剪与脏区或滚屏视口不相交的视觉子树，并在每帧末零分配更新 **`MacWindowRoot.Telemetry`**（`MacFrameTelemetry`）。

---

## 3. `IMacCanvas` 渲染抽象解耦

所有控件的绘制代码**严禁**直接引用 `SkiaSharp` 类型，而是面向 `MacUI.Sharp.Abstractions.IMacCanvas` 编程。这一边界带来两大核心收益：

- **零依赖核心库**：`MacUI.Sharp` 保持纯 C# 托管代码，无需加载任何平台原生二进制即可完成逻辑编译与单元测试。
- **确定性渲染测试**：生产环境由 `SkiaMacCanvas` 渲染到 GPU/CPU 画布；单元测试由 `RecordingCanvas` 捕获全部绘图指令（`DrawRecord`），可精确断言状态栈平衡（`SaveDepth == 0`）、绘制指令序列、毛玻璃调用及文本输出。

### `IMacCanvas` 核心指令集

| 类别 | 接口方法 | 苹果视觉用途 |
| :--- | :--- | :--- |
| 状态与变换 | `Save`, `Restore`, `Translate`, `Scale`, `Rotate` | 控件局部坐标系、按压微缩放、旋转加载环 |
| 裁剪 | `ClipRect`, `ClipRoundRect(..., squircle: true)` | 滚动视口裁剪、圆角容器内容裁剪、窗口超椭圆裁剪 |
| 几何与路径 | `Clear`, `DrawRect`, `DrawRoundRect`, `DrawEllipse`, `DrawLine`, `DrawPath` | 按钮胶囊、交通灯圆点、复选框对勾、SF 风格矢量图标 |
| 光影与材质 | `DrawShadow`, `DrawBackdropBlur` | 多层柔和投影/内凹阴影、macOS Vibrancy 与 Liquid Glass 背景模糊 + 顶部高光描边 |
| 文本排版 | `MeasureText`, `DrawText` | 自动回退字体测量、单行截断省略号与自动换行绘制 |

### Apple Squircle 连续曲率圆角与 Skia 多级资源缓存

标准圆角矩形在直线与圆弧相接处曲率不连续（G¹ 连续），而 macOS / iOS 界面常用超椭圆（Superellipse / Squircle，G² 连续）来获得更顺滑的圆角过渡。`IMacCanvas.DrawRoundRect`、`ClipRoundRect`、`DrawShadow` 和 `DrawBackdropBlur` 默认开启 `squircle = true`，由 `MacUI.Sharp.Skia.SquirclePathBuilder` 生成连续曲率 `SKPath`，并配合 **`SkiaResourceCaches`** 与池化画布大幅降低每帧开销：

- **`SquirclePathCache`**（进程共享有界 LRU，默认 `256` 项）：以原点归一化坐标与 `0.25 DIP` 量化步进为键缓存 `SKPath`，并采用线程安全租约机制与零分配平移复用（`CopyTranslatedTo` / `AddTranslatedTo`），避免高频重绘反复构造原生路径。
- **`SkiaBlurFilterCache`** & **半分辨率背景模糊**：按量化模糊半径与缩放比例缓存高斯 `SKImageFilter` 与 `SKMaskFilter`；在默认的 `MacPerformanceMode.Balanced` 模式下，Liquid Glass 背景模糊先以 `0.5x` 降采样再执行模糊（片元计算量降至约 `1/4`），`PowerSaver` 则改用轻量磨砂 tint 跳过多遍模糊。
- **`SkiaShadowBitmapCache`**：在 `Balanced` 模式下将外投影预渲染为有界 LRU `SKImage` 贴图，实现单四边形快速阴影绘制。
- **`SkiaFontCache`** & **`FrostedGrainShaderCache`**：复用配置好的 `SKFont` / `SKFontMetrics` 与确定性 Perlin 分形微噪点 `SKShader`；同时 `SkiaSurfaceHost.BorrowCanvas()` 池化复用 `SkiaMacCanvas` 及内部 `SKPaint` / `SKPath` 缓冲，减少每帧原生内存分配。

### 真字体文本测量：`IMacTextMeasurer` 与 `SkiaTextMeasurer`

纯托管核心库 `MacUI.Sharp` 无法直接引用 SkiaSharp，但准确测量中文（CJK）、比例西文（如 `i` 与 `W`）和混合脚本的文本宽度对光标定位与自动换行至关重要。框架在核心层定义了可插拔接口 **`IMacTextMeasurer`**（`MeasureSingleLineWidth`、`MeasurePrefixWidth`、`HitTestCaretIndex`、`Measure`）并挂载于 `MacTextMetrics.CustomMeasurer`：

- 在 Skia 桌面及离屏环境中，`SkiaTextMeasurer.EnsureRegistered()` 自动注册基于真实 `SKFont.GetGlyphWidths` 与多脚本回退分段（`SkiaTypefaceCache`）的 **`SkiaTextMeasurer.Shared`**，保证布局测量、光标命中位置与 `SkiaMacCanvas.DrawText` 的实际绘制宽度严格对齐；
- 在零原生依赖的无头测试中，若未注册 Skia 测量器，则平滑回退至内置跨脚本启发式算法。

### 窗口形变管线：`MacGenieMeshCalculator` 与 `MacGenieEffectRenderer`

实验性 macOS 神奇最小化 / 恢复效果同样遵循“核心纯数学 + Skia 光栅 + 平台叠加”三层解耦：

1. **核心数学求解（`MacUI.Sharp.Abstractions.MacGenieMeshCalculator`）**：纯 C# 求解 2 阶段升余弦 S 曲线漏斗几何，支持四向任务栏（`MacDockEdge`），通过 `BuildTriangleMesh(...)` 生成行优先索引三角网格（`positions`、`texCoords`、`indices`、`opacity`），可在无 GPU 环境下进行确定性单元测试。
2. **Skia 纹理网格渲染（`MacUI.Sharp.Skia.MacGenieEffectRenderer`）**：利用 `SKVertices.CreateCopy` + `SKCanvas.DrawVertices` 将窗口截图纹理贴合至变形三角网格，并同步绘制随进度柔和衰减的变形轮廓投影；提供 `RenderFrameToBitmap` 直接覆写复用预乘 BGRA32 位图，消除每帧内存分配。
3. **平台透明叠加呈现**：由 `Win32GenieAnimator`（`WS_EX_LAYERED` + `UpdateLayeredWindow`）与 `X11GenieAnimator`（32-bit ARGB `override_redirect` + `XPutImage`）以 60–120 FPS 驱动呈现。

---

## 4. 多目标框架编译与 `.NET 4.8` 兼容层

MacUI.Sharp 面向桌面端使用，支持 `.NET Framework 4.8` 及 `.NET 8–11` 共 5 个目标框架（**不包含 `netstandard2.0`**）：

```xml
<MacUITargetFrameworks>net48;net8.0;net9.0;net10.0;net11.0</MacUITargetFrameworks>
```

通过 `Directory.Build.props` 统一启用 `<LangVersion>latest</LangVersion>`、`<Nullable>enable</Nullable>`、`<ImplicitUsings>enable</ImplicitUsings>` 和 `<Deterministic>true</Deterministic>`；在 `.NET 8–11` 目标框架下全面开启 `<IsAotCompatible>true</IsAotCompatible>`、`<IsTrimmable>true</IsTrimmable>` 与 SourceLink 源码调试支持，同时使用以下兼容层保证单一代码库在全部 5 个 TFM 上零分叉编译：

| 兼容机制 | 所在文件 / 配置 | 解决的问题 |
| :--- | :--- | :--- |
| 引用程序集包 | `Directory.Build.props` 条件引用 `Microsoft.NETFramework.ReferenceAssemblies.net48` | 在 Windows 和 Linux 上均无需手动安装 .NET Framework 4.8 Developer Pack 即可编译 `net48` 目标 |
| 编译器特性 Polyfill | `src/MacUI.Sharp/Compatibility/CompilerPolyfills.cs` | 在 `net48` 下内嵌 `IsExternalInit`、`RequiredMemberAttribute`、`CompilerFeatureRequiredAttribute` 与 `SetsRequiredMembersAttribute`，使 `record`、`readonly record struct`、`init` 和 `required` 全版本可用 |
| 数学函数 Polyfill | `src/MacUI.Sharp/Compatibility/MathPolyfills.cs` | 提供 `MathHelper.Clamp`、`MathHelper.Cbrt`、`MathHelper.Lerp` 与 `MathHelper.Approximately`：在 `NET5_0_OR_GREATER` 下直接转发至内联的 `Math.Clamp` / `Math.Cbrt`，在 `net48` 下提供等价精确实现（尤其支撑 OKLCH 色彩空间的立方根计算） |
| 平台检测封装 | `src/MacUI.Sharp/Platform/PlatformInfo.cs` | 在 `NET5_0_OR_GREATER` 使用 `OperatingSystem.IsWindows()` / `IsLinux()`，在 `net48` 使用 `RuntimeInformation.IsOSPlatform(...)` |
| 统一 P/Invoke 策略 | `MacUI.Sharp.Win32` & `MacUI.Sharp.Linux` | 统一采用经典 `[DllImport]` 而非仅限 .NET 7+ 的 `[LibraryImport]`，保证 5 个 TFM 共用同一套互操作代码路径，降低维护与测试矩阵风险 |
| 中央包版本管理 | `Directory.Packages.props` | 全局锁定 `SkiaSharp 3.119.4`、`Avalonia.Angle.Windows.Natives` 与 `xunit.v3.mtp-v1 3.2.2`，避免多项目版本漂移 |

### `.NET 4.8` 编码红线（贡献者须知）

在编写或修改任何框架代码时，需始终遵守以下跨 TFM 规范：

- 使用 `MathHelper.Clamp` / `MathHelper.Cbrt` / `MathHelper.Lerp`，禁止裸调 `Math.Clamp` / `Math.Cbrt`。
- 字符串不区分大小写包含判断使用 `str.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0`，禁止使用 `string.Contains(string, StringComparison)`。
- 字符串切片使用 `Substring(...)`，禁止在 `net48` 代码路径中使用 `str[..n]` 范围索引语法。
- 禁止在未加 `#if NET5_0_OR_GREATER` 保护时调用 `HashCode.Combine`、`Dictionary.GetValueOrDefault` 或 `Collection.TryAdd`。

---

## 5. 目录结构概览

```text
MacUI.Sharp/
├── Directory.Build.props          # 全局目标框架（net48;net8.0–11.0）、Nullable、LangVersion 与 net48 引用程序集配置
├── Directory.Packages.props       # 中央 NuGet 版本管理
├── global.json                    # 配置 Microsoft.Testing.Platform 测试运行器
├── MacUI.Sharp.sln                # 完整解决方案文件
├── src/
│   ├── MacUI.Sharp/               # 核心纯托管 UI 框架
│   │   ├── Abstractions/          # IMacCanvas, IMacTextMeasurer, IMacTrayIcon, WindowTransitions (MacGenieMeshCalculator), RenderBackend
│   │   ├── Animation/             # SpringParameters, MacSprings, SpringAnimation, EasingCurves, AnimationClock
│   │   ├── Binding/               # MacObservableProperty<T>, MacObservableList<T>, MacRelayCommand, MacValidator<T>
│   │   ├── Compatibility/         # CompilerPolyfills, MathPolyfills (MathHelper)
│   │   ├── Controls/              # 125 个苹果风格原生控件（Buttons/Charts/DataGrid/Display/Feedback/Input/Menus/Navigation/Pickers/Selectors/Showcase/Workspace）
│   │   ├── Core/                  # MacElement 脏标志可视化树、MacTextMetrics 与链式构建扩展
│   │   ├── Data/                  # MacVirtualizingViewport, MacSelectionModel
│   │   ├── Design/                # OklchColor, OklchColorMath, MacDynamicColor
│   │   ├── Graphics/              # DrawRecord, RecordingCanvas
│   │   ├── Input/                 # FocusManager, PointerRouter
│   │   ├── Layout/                # MacStackPanel, MacGrid, MacDockPanel, MacWrapPanel, MacUniformGrid, MacViewbox, MacResizablePane, MacSplitView, MacScrollViewer
│   │   ├── Localization/          # MacLocalization 多语言引擎 (zh-CN / en-US / 自定义字典)
│   │   ├── Overlay/               # MacPopupLayer, PopupPositioner
│   │   ├── Platform/              # PlatformInfo 运行时 OS 检测
│   │   ├── Primitives/            # MacPoint, MacSize, MacRect, MacThickness, MacCornerRadius, MacColor, Brush, Shadow, MacImageSource
│   │   ├── Text/                  # MacTextSelection, MacUndoRedoStack<T>
│   │   └── Theme/                 # MacTheme, MacSystemColors, MacTypography, ControlSizeMetrics
│   ├── MacUI.Sharp.Desktop/       # 一键桌面聚合包（Metapackage：聚合 Core + Skia + Win32 + Linux）
│   ├── MacUI.Sharp.Skia/          # SkiaMacCanvas, SkiaTextMeasurer, HarfBuzz, SkiaResourceCaches, MacGenieEffectRenderer, SkiaSnapshotExporter
│   ├── MacUI.Sharp.Win32/         # Win32 宿主、Imm32 IME、OLE 拖拽、Win32TrayIcon、IOsPopupWindow、Win32GenieAnimator 与 ANGLE/WGL/Vulkan/DIBSection 呈现器
│   └── MacUI.Sharp.Linux/         # Linux X11 & 原生 Wayland 宿主、XDG Portal、Xdnd、XIM IME、LinuxTrayIcon、X11GenieAnimator 与呈现器
├── samples/
│   └── MacUI.Sharp.Demo/          # 14 页中英文示例程序（125 控件 + 342 矢量图标 + Genie/Retina 截图导出）
├── tests/
│   └── MacUI.Sharp.Tests/         # xUnit v3 自动化单元测试套件（覆盖 net48 及 net8.0–11.0 全部 5 个目标框架）
└── docs/
    ├── development/               # 架构设计、平台后端、自定义控件开发指南
    ├── usage/                     # 快速上手、统一快捷封装、125 控件百科、专业控件与 Genie、主题与 Liquid Glass、企业级数据与图表
    └── help/                      # 常见问题与排错手册
```

---

## 延伸阅读

- [性能模式、帧率解锁与渲染优化](../usage/performance-and-frame-rate.md)
- [平台后端与 GPU 降级深度解析](./platform-backends.md)
- [自定义苹果风格控件开发指南](./custom-controls.md)
- [主题系统与 Liquid Glass 材质指南](../usage/theming-and-liquid-glass.md)
