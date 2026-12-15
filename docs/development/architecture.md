# MacUI.Sharp 架构设计指南

本文介绍 **MacUI.Sharp（V0.8-RC4 / `0.8.0-rc.4`）** 的整体分层设计、可视化元素树与两阶段布局流程、分层渲染API契约（`IMacCanvas` / `IMacVectorCanvas` / `IMacCanvasSnapshotProvider`）、Unicode 国际文本与 HarfBuzz 排版栈、Skia 多级缓存与资源治理、多格式离屏导出、**Series 0.8 核心引擎 V1.0**（路由事件、`SaveLayer` 组合不透明度、`MacStoryboard` & `MacStyleSheet`、`MacTooltipService`、`MacSingleLineEditCore`）、**端到端跨平台无障碍架构**（`MacAccessibilityTreeBuilder` 虚拟子节点 → Win32 UIA 深度模式 / Linux AT-SPI2 D-Bus 桥接）、`.NET Framework 4.8` 及 `.NET 8–11` 多目标编译与 NativeAOT / Trimming 方案，以及仓库目录结构。

---

## 1. 分层架构总览

MacUI.Sharp 采用单向依赖的分层结构，将 **控件逻辑与视觉主题**、**SkiaSharp 渲染API实现** 和 **操作系统窗口宿主** 彻底解耦，使核心库在没有桌面窗口和 GPU 的 CI 环境中也能独立完成布局、文本逻辑与绘制断言测试。

```mermaid
flowchart TB
    App["应用层 / 官方示例程序<br/>(MacUI.Sharp.Demo · 14 页 / 125+ 控件)"]

    subgraph Core["核心 UI 框架层 (MacUI.Sharp)"]
        Controls["MacUI.Sharp.Controls<br/>125+ 仿 macOS 控件 (100% 语义无障碍) + 342 矢量图标 (MacIconCatalog) + MacForm"]
        Layout["MacUI.Sharp.Layout &amp; Input &amp; Overlay<br/>Stack / Grid / MacCanvas / MacGridSplitter / SplitView / Scroll / MacRoutedEvent&lt;TArgs&gt; / MacKeyChord / PopupLayer / MacTooltipService"]
        Element["MacUI.Sharp.Core &amp; Binding &amp; Data<br/>MacElement (SaveLayer 组合透明/RenderTransform/ZIndex) / MacUndoHistory / MacAccessibilityTreeBuilder (含虚拟子节点) / ICommand / 虚拟化"]
        TextCore["MacUI.Sharp.Text<br/>MacUnicodeBiDi (UAX #9) / MacGraphemeCluster (UAX #29) / MacSingleLineEditCore / MacFontRegistry / MacFormattedText"]
        Design["MacUI.Sharp.Design / Theme / Animation / Localization<br/>OKLCH 品牌主题派生 / MacStyle &amp; MacStyleSheet / 弹簧物理 &amp; MacStoryboard / MacLocalization (JSON/CLDR)"]
        Abs["MacUI.Sharp.Abstractions &amp; Primitives<br/>IMacCanvas / IMacVectorCanvas / IMacCanvasSnapshotProvider / IMacTextMeasurer / IMacTextShaper / IMacAccessibilityProvider"]
        Graphics["MacUI.Sharp.Graphics<br/>RecordingCanvas (IMacCanvas + IMacVectorCanvas 无头断言画布)"]
    end

    subgraph Skia["矢量与光栅渲染层 (MacUI.Sharp.Skia)"]
        SkiaCanvas["SkiaMacCanvas &amp; 文本排版栈<br/>SkiaHarfBuzzTextShaper (GPOS/缓冲池) / SkiaTextMeasurer (区间缓存/O(N)换行) / SkiaTypefaceCache"]
        SkiaCache["SkiaResourceCaches &amp; 着色/媒体缓存<br/>Squircle / 9-Slice 阴影 / 渐变着色器 LRU / 192 MiB SkiaImageCache (EXIF/降采样/流式 APNG) / SkiaLiquidGlassShader (SkSL)"]
        SkiaHost["SkiaSurfaceHost &amp; MacGenieEffectRenderer &amp; SkiaSnapshotExporter<br/>持久 GPU 离屏层 &amp; ClearType/Xft.rgba 亚像素几何 / PNG·WebP·JPEG·SVG·PDF 多格式导出"]
    end

    subgraph Platform["原生桌面宿主层 (MacUI.Sharp.Desktop 一键聚合)"]
        Win32["MacUI.Sharp.Win32<br/>无边框窗口 / Imm32 IME / OLE DragDrop / Win32TrayIcon / IOsPopupWindow / ClearType 亚像素探测<br/>Win32AccessibilityProvider (UIA 深度模式 / UiaRaise* / TTL 缓存) · ANGLE EGL → WGL → Vulkan → DIBSection"]
        Linux["MacUI.Sharp.Linux<br/>X11 &amp; 原生 Wayland (xdg_toplevel/wl_seat) / XDG Portal / Xdnd / XIM / Xft.rgba 亚像素探测<br/>LinuxAccessibilityBridge (libdbus-1.so.3 AT-SPI2 D-Bus &amp; 实时信号) · WaylandEgl/Shm · EGL → GLX → Vulkan → XPutImage"]
    end

    App --> Controls
    App --> Win32
    App --> Linux
    Controls --> Layout
    Controls --> Element
    Controls --> TextCore
    Controls --> Design
    Layout --> Element
    Element --> Abs
    TextCore --> Abs
    Graphics --> Abs
    SkiaCanvas --> Abs
    SkiaCanvas --> TextCore
    SkiaCanvas --> SkiaCache
    SkiaHost --> SkiaCanvas
    SkiaHost --> SkiaCache
    Win32 --> SkiaHost
    Win32 --> Abs
    Linux --> SkiaHost
    Linux --> Abs
```

### 解决方案模块与依赖关系

| 项目 | 程序集名 | 职责 | 项目依赖 | 主要 NuGet 依赖 |
| :--- | :--- | :--- | :--- | :--- |
| `src/MacUI.Sharp.Desktop` | `MacUI.Sharp.Desktop` | **一键桌面聚合包（Metapackage）**，将 Core、Skia 渲染API 与 Windows / Linux 桌面后端打包为单一入口，推荐桌面应用直接安装 | `MacUI.Sharp`, `MacUI.Sharp.Skia`, `MacUI.Sharp.Win32`, `MacUI.Sharp.Linux` | 传递聚合上述 4 个包 |
| `src/MacUI.Sharp` | `MacUI.Sharp` | 几何与导出原语（`MacImageExportFormat` / `MacPdfPage` / `MacPdfMetadata`）、OKLCH 色彩与品牌主题派生、代码优先样式表（`MacStyle` / `MacStyleSheet`）、增强 `MacLocalization`（JSON/CLDR 复数/区域回退）、弹簧物理与 `MacStoryboard` 编排、脏标志可视化树（`SaveLayer` 组合不透明度/`RenderTransform`/`ZIndex`/`MacUndoHistory`）、统一路由事件（`MacRoutedEvent<TArgs>`）、布局与浮层（`MacCanvas`/`MacGridSplitter`/`MacTooltipService`）、文本内核（`MacUnicodeBiDi`/`MacGraphemeCluster`/`MacSingleLineEditCore`/`MacFontRegistry`/`MacFormattedText`）、分层绘制契约与无障碍树构建器（`MacAccessibilityTreeBuilder` 含虚拟子节点）、**125+ 个控件（100% 语义无障碍）**、**342 个内置矢量图标（`MacIconCatalog`）**、完整 `ICommand`/`INotifyDataErrorInfo`/`MacForm` 与 `RecordingCanvas` | 无（纯托管零原生依赖） | `net48` 下仅编译期引用 `Microsoft.NETFramework.ReferenceAssemblies.net48` |
| `src/MacUI.Sharp.Skia` | `MacUI.Sharp.Skia` | `IMacCanvas` / `IMacVectorCanvas` / `IMacCanvasSnapshotProvider` 的 SkiaSharp 渲染API实现、`SkiaHarfBuzzTextShaper`（OpenType GSUB/GPOS 与缓冲池）、`SkiaTextMeasurer`（宽度有效区间布局缓存与 `O(N)` 换行）、`SkiaTypefaceCache`（自定义字体与 CJK/Emoji 脚本感知回退）、`SkiaResourceCaches`（Squircle、9-Slice 阴影、渐变着色器 LRU、磨砂微噪点与动态 DPI 失效）、`SkiaImageCache`（192 MiB 预算 + EXIF + 降采样）、`SkiaAnimatedImageDecoder`（GIF/WebP/流式 APNG）、`SkiaLiquidGlassShader`（SkSL 折射光晕边缘）、`SkiaSurfaceHost`（亚像素几何与持久 GPU 离屏层）、`MacGenieEffectRenderer` 与 `SkiaSnapshotExporter`（PNG / WebP / JPEG / SVG / 多页 PDF 导出） | `MacUI.Sharp` | `SkiaSharp` + `SkiaSharp.HarfBuzz` + Win32/Linux Skia & HarfBuzz NativeAssets |
| `src/MacUI.Sharp.Win32` | `MacUI.Sharp.Win32` | Windows 原生窗口循环（按需休眠）、`WM_NCCALCSIZE` / `WM_NCHITTEST` 无边框自绘与 Win11 贴靠布局、`Imm32` IME 候选跟随、AOT OLE `IDropTarget`/`DoDragDrop`、`IRichClipboard`、`IAdvancedWindowCapability`、`IOsPopupWindow`、`Win32TrayIcon`、`Win32GenieAnimator`、Per-Monitor V2 DPI、ClearType LCD 亚像素探测、`Win32AccessibilityProvider`（UIA 深度模式、实时 `UiaRaise*` 事件与 TTL 快照缓存），以及自愈式 ANGLE/WGL/Vulkan/DIBSection 呈现器 | `MacUI.Sharp`, `MacUI.Sharp.Skia` | `Avalonia.Angle.Windows.Natives` |
| `src/MacUI.Sharp.Linux` | `MacUI.Sharp.Linux` | Linux X11 与真实原生 Wayland（`wl_compositor`/`xdg_toplevel`/`wl_shm`/`wl_egl_window`/`wl_seat`/32 个 `wl_interface`）事件循环、非阻塞 XDG Portal 文件框、双向 Xdnd v5 拖拽、D-Bus SNI `LinuxTrayIcon`、`XIM` / `zwp_text_input_v3` IME、`X11GenieAnimator`、`Xft.rgba` 亚像素探测、`LinuxAccessibilityBridge`（动态 `libdbus-1.so.3` 真实 AT-SPI2 D-Bus 注册、实时信号发射与安全离线回退），以及 WaylandEgl/Shm 与自愈式 EGL/GLX/Vulkan/XPutImage 呈现器 | `MacUI.Sharp`, `MacUI.Sharp.Skia` | 系统原生 `libX11` / `libwayland-client` / `libdbus-1` / `libEGL` / `libGL` |
| `samples/MacUI.Sharp.Demo` | `MacUI.Sharp.Demo` | 14 页中英文交互式示例程序（展示全部 125+ 控件、Series 0.8 核心引擎特性与 342 图标，支持 `--lang`、`--genie`、`--live-smoke-ms`、`--screenshot-all` 与 `--screenshot-genie`） | 上述核心项目 | 继承自项目引用 |
| `tests/MacUI.Sharp.Tests` | `MacUI.Sharp.Tests` | 覆盖 `.NET Framework 4.8` 及 `.NET 8–11` 全 5 个目标框架的自动化单元测试套件，涵盖色彩、路由事件、`SaveLayer` 组合不透明度、`MacStoryboard`/`MacStyleSheet`、`MacTooltipService`、`MacSingleLineEditCore`、BiDi/字素簇/HarfBuzz 排版、脏标志布局、全部 125+ 控件、全链路 UIA/AT-SPI2 无障碍、Skia 缓存治理、SkSL/多格式导出与平台回归 | 上述核心项目 | `xunit.v3.mtp-v1` (Microsoft Testing Platform) |

---

## 2. 可视化树与两阶段布局流程

MacUI.Sharp 的所有可见控件和容器均继承自 `MacUI.Sharp.Core.MacElement`，采用与 WPF / Avalonia 同源但更轻量的 **两阶段布局模型（Measure → Arrange → Render）**，并全部使用设备无关像素（DIP，`float`）作为逻辑坐标单位。

```mermaid
flowchart LR
    A["1. Measure(availableSize)<br/>自顶向下传递约束<br/>自底向上汇总 DesiredSize"] --> B["2. Arrange(finalRect)<br/>父容器分配绝对 Bounds<br/>子元素完成内部排布"]
    B --> C["3. AnimationClock.Tick(dt)<br/>推进 SpringAnimation 与缓动状态"]
    C --> D["4. Render(IMacCanvas)<br/>分层渲染API绘制背景/阴影/液态玻璃/文本"]
    D --> E["5. Present(ISurfacePresenter)<br/>按 DPI 与亚像素几何提交 GPU/CPU 帧缓冲"]
```

### 2.1 元素树核心职责

1. **主题继承（`EffectiveTheme`）**：`MacElement` 支持节点级覆写 `LocalTheme`（亦可通过链式扩展 `.WithTheme(...)` 设置），未显式指定时沿 `Parent` 链向上查找，直至 `MacWindowRoot` 提供的全局主题（默认 `MacTheme.Light()`）。切换浅色/深色、Classic/Liquid Glass 或 8 种苹果强调色时，整棵树立即生效，无需手动逐个遍历重绑样式。
2. **保留式脏标志两阶段布局（`IsMeasureDirty` / `IsArrangeDirty`）**：
   - 每个 `MacElement` 维护独立的 `IsMeasureDirty` 与 `IsArrangeDirty` 脏标志以及上次约束缓存（`_lastMeasureAvailable` / `_lastArrangeRect`）。
   - `Measure(MacSize availableSize)`：当 `!IsMeasureDirty && _hasMeasured && ApproximatelySize(_lastMeasureAvailable, availableSize)` 时直接 `O(1)` 返回缓存的 `DesiredSize`，跳过整个子树的重复测量；否则扣除 `Margin`、应用显式 `Width/Height/Min/Max` 约束后调用 `MeasureOverride`，并自动置位 `IsArrangeDirty = true`。
   - `Arrange(MacRect finalRect)`：当 `!IsArrangeDirty && _hasArranged && ApproximatelyRect(_lastArrangeRect, finalRect)` 时直接短路跳过，否则调用 `ArrangeOverride` 更新最终 `Bounds`。
   - 调用 `InvalidateMeasure()` / `InvalidateArrange()` 会精确沿祖先链传播脏标志至 `MacWindowRoot`，保证仅受影响的分支重新布局。
3. **视觉树生命周期、对齐 / `ZIndex`、2D `RenderTransform` 与组合不透明度**：
   - `MacElement` 提供 `AttachedToVisualTree` / `DetachedFromVisualTree` 生命周期回调与事件（卸载时自动联动 `MacTooltipService`、弹窗与指针捕获清理），并在布局阶段支持水平/垂直对齐（`HorizontalAlignment` / `VerticalAlignment`）及可观察 `MacGrid` 轨道、`MacCanvas` 绝对定位与 `MacGridSplitter` 交互分割；
   - 渲染与命中测试均遵循 `ZIndex` 层级排序，对设置了 2D `RenderTransform` 的节点自动执行正向矩阵变换绘制与逆矩阵精确命中换算，并对非不透明复合容器自动启用 `SaveLayer` 离屏组合成（详见第 4.2 节）。
4. **命中测试、统一路由事件、Popup 焦点闭环与 IME 光标同步**：
   - `HitTest(MacPoint point)` 按 `ZIndex` 与逆序遍历 `Children`，尊重 `IsVisible`、`IsHitTestVisible` 与 2D 逆变换；`MacPopupLayer`、独立 OS 顶层弹窗（`IOsPopupWindow`）与 `MacAlertDialog` / `MacSheet` 模态遮罩自然拦截底层交互，并在关闭 Popup 后自动恢复打开前的键盘焦点。
   - `PointerRouter`、`FocusManager` 与统一路由事件系统（`MacRoutedEvent<TArgs>`，详见第 4.1 节）协同管理悬停链路、捕获与丢失恢复（`OnPointerCaptureLost`）、应用内拖拽（`MacDragDropManager`）、和弦快捷键（`MacChordGestureRouter`）以及 `Tunnel` → `Bubble` 事件派发，并在焦点或文本光标变更时通过 `MacWindowRoot.SyncImeCaretRect()` 实时同步系统 IME 候选窗位置。
5. **事件驱动按需唤醒（`RenderOnDemand`）、脏区局部重绘与子树裁剪**：
   - `MacPlatformOptions.RenderOnDemand` 默认启用（`true`）。除了 `MacWindowRoot.HasPendingRender` 外，元素树与 `MacTooltipService` 还通过零分配的 **`GetNextAnimationWakeDelaySeconds()`** / **`GetNextWakeDelaySeconds()`** 向平台宿主精确汇报下次唤醒延迟：`0.0` 表示连续满帧动画（如页面过渡、弹簧拖动、平滑滚动、工具提示淡入淡出），正秒数表示低频事件唤醒（如 `530 ms` 光标闪烁、工具提示冷启动悬停计时、`12 Hz` 旋转加载环或 Toast 倒计时），`null` 表示完全静止。
   - 当全部节点均静止且无视觉脏区时，宿主平台停止无效重绘并进入内核级阻塞休眠（Win32 `MsgWaitForMultipleObjects` / Linux `TryWaitForDisplayEvent`），待机 CPU 与 GPU 占用趋近于 0%；即便在 `MacFrameRateLimitMode.Unlimited` 解锁动画帧率模式下，静止画面依然立刻回落至 0 FPS 休眠。
   - 绘制时，`MacDirtyRectTracker` 将局部脏矩形合并，配合 `SkiaSurfaceHost` 的**持久 GPU 离屏保留层（Retained GPU Offscreen Layer）**完成无闪烁局部重绘；`MacRenderCullContext` 自动裁剪与脏区或滚屏视口不相交的视觉子树，并在每帧末零分配更新 **`MacWindowRoot.Telemetry`**（`MacFrameTelemetry`）。

---

## 3. 分层渲染API契约、排版栈与 Skia 资源治理

Series 0.6 将渲染API抽象升级为可组合的三层绘制契约，并在核心库与 `MacUI.Sharp.Skia` 之间构建了完整的国际排版引擎、有界缓存治理体系与多格式离屏导出能力。所有控件绘制代码依然**严禁**直接引用 `SkiaSharp` 类型，以保持核心库的纯托管零原生依赖特性与确定性无头测试能力。

### 3.1 分层绘制契约：`IMacCanvas`、`IMacVectorCanvas` 与 `IMacCanvasSnapshotProvider`

| 契约接口 | 实现方 | 核心方法 | 设计职责与典型用途 |
| :--- | :--- | :--- | :--- |
| **`IMacCanvas`**（核心 2D 渲染API） | `SkiaMacCanvas`、`RecordingCanvas` | `Save` / `SaveLayer(opacity, bounds)` / `Restore`、`Translate` / `Scale` / `Rotate`、`ClipRect` / `ClipRoundRect(..., squircle: true)`、`Clear`、`DrawRect` / `DrawRoundRect` / `DrawEllipse` / `DrawLine` / `DrawPath`、`DrawShadow`、`DrawBackdropBlur`、`MeasureText` / `DrawText`、`DrawImage` | 覆盖全部常规控件所需的状态栈、Apple 超椭圆裁剪与绘制、多层投影、Vibrancy / Liquid Glass 背景模糊、文本排版与带裁剪的图像绘制 |
| **`IMacVectorCanvas`**（可选矢量扩展） | `SkiaMacCanvas`、`RecordingCanvas` | `ClipPath(MacVectorPath)`、`DrawPath(MacVectorPath, MacBrush?, MacStrokeStyle?)`、`ConcatMatrix(MacMatrix2D)`、`SaveLayer(opacity, MacBlendMode, bounds)` | 支持遵循 `MacPathFillRule` 的任意矢量路径裁剪、带端帽/连接/斜接/虚线/渐变画刷的完整描边（`MacStrokeStyle`）、完整 2D 仿射矩阵拼接，以及带混合模式（`MacBlendMode`）的离屏合成层 |
| **`IMacCanvasSnapshotProvider`**（可选纹理快照） | `SkiaMacCanvas`（配合 `IMacCanvasSnapshot`） | `CaptureSnapshot(logicalBounds, renderAction)`、`TryDrawSnapshot(snapshot, destRect, opacity)` | 面向页面转场、标签页切换与复杂浮层动画：基于 GPU `GRContext` 零回读（或软件 HiDPI 光栅）执行单次离屏捕获，并在后续帧以硬件双线性滤波合成，使复杂 Liquid Glass 子树在 60–240 FPS 过渡期间避免重复重绘 |

- **无头确定性断言（`RecordingCanvas`）**：同时实现 `IMacCanvas` 与 `IMacVectorCanvas`，按顺序记录 `DrawRecord`、`RecordedClipPath`、`RecordedStyledPath`、拼接的 `MacMatrix2D` 与 `RecordedBlendLayer`。单元测试无需初始化 GPU 或窗口，即可精确断言状态栈平衡（`SaveDepth == 0`）、路径裁剪、虚线描边、混合层及文本输出。

### 3.2 跨平台文本与国际排版栈

Series 0.6 将文本分析、复杂脚本塑形、布局测量与字体回退拆分为职责清晰的 5 层协作栈，兼顾 `.NET 4.8` 至 `.NET 11` 的 NativeAOT 兼容性与高精度排版表现：

```mermaid
flowchart LR
    Input["逻辑 UTF-16 文本<br/>&amp; MacTextStyle / MacFormattedText"] --> BiDi["1. MacUnicodeBiDi<br/>(UAX #9 双向算法)"]
    Input --> Grapheme["2. MacGraphemeCluster<br/>(UAX #29 扩展字素簇 &amp; Emoji 路由)"]
    BiDi --> Typeface["5. SkiaTypefaceCache<br/>(MacFontRegistry 自定义字体 + CJK/Emoji 回退)"]
    Grapheme --> Typeface
    Typeface --> Shaper["3. SkiaHarfBuzzTextShaper<br/>(OpenType GSUB/GPOS + 缓冲池 + TextBlob LRU)"]
    Typeface --> Measurer["4. SkiaTextMeasurer<br/>(宽度有效区间布局缓存 + O(N) 换行)"]
    Shaper --> Draw["SkiaMacCanvas.DrawText<br/>(与测量/光标命中严格像素对齐)"]
    Measurer --> Draw
```

1. **`MacUnicodeBiDi`（UAX #9 双向算法）**：位于核心库 `MacUI.Sharp.Text`，零原生依赖且兼容 NativeAOT，完整实现段落方向推导、显式嵌入/覆盖/隔离控制（`LRE`/`RLE`/`LRO`/`RLO`/`LRI`/`RLI`/`FSI`/`PDI`/`PDF`）、弱/中性类型解析、配对括号算法（BPA）、隐式层级计算、L1 空白重置与 L2 视觉重排，输出不切分 UTF-16 代理对的 `MacBiDiRun` 序列，支撑阿拉伯文、希伯来文与拉丁/CJK 混合排版。
2. **`MacGraphemeCluster`（UAX #29 扩展字素簇引擎）**：位于 `MacUI.Sharp.Text`，以零分配方式提供 `GetNextClusterEnd`、`GetPreviousClusterStart` 与 `MacGraphemeSlice` 迭代。无论光标步进、选区扩展还是长词断行，都能完整保留代理对、组合附加符号、国旗区域指示符对、肤色修饰符与 Emoji ZWJ 链，并精确识别 Emoji 呈现（`U+FE0F` / `U+20E3` / ZWJ）与文本呈现（`U+FE0E`）路由。
3. **`SkiaHarfBuzzTextShaper`（OpenType GSUB/GPOS 与原生缓冲池）**：实现 `IMacTextShaper`，基于 `HarfBuzzSharp.Font` 与 `SkiaSharp.HarfBuzz` 提供 OpenType GSUB/GPOS 塑形、字距微调（Kerning）、显式特性标签（如 `tnum`、`liga`、`calt`、`zero`、`-kern`、`+smcp`）、BiDi 显式运行方向控制与合成斜体（Synthetic Oblique）。内置多级线程安全缓存与池化机制：
   - 按字族缓存 HarfBuzz 塑形器（默认 `64` 项）、塑形结果 `MacTextShapingResult` LRU（默认 `1024` 项）与定位 `SKTextBlob` LRU（默认 `512` 项）；
   - 维护线程安全的原生 `HarfBuzzSharp.Buffer` 对象池（默认池容 `8` 个，单条最高 `4096` 字符复用），大幅减少高频排版时的原生内存分配；若运行环境缺失 HarfBuzz 原生资产则自动平滑降级。
4. **`SkiaTextMeasurer`（宽度有效区间布局缓存与 `O(N)` 换行）**：实现 `IMacTextMeasurer` 并自动注册至 `MacTextMetrics.CustomMeasurer`（零原生依赖的无头单测则回退至核心启发式测量），确保布局尺寸、`MeasurePrefixWidth`、`HitTestCaretIndex` 与实际绘制宽度严格对齐：
   - **宽度有效区间布局缓存（Width-Validity Layout Cache）**：每个 `LayoutCacheEntry` 在按 `LayoutBaseKey` 分桶的 LRU 中不仅保存请求宽度，还记录该换行方案成立的 `[ValidMinWidth, ValidMaxWidth)` 有效区间（默认 `512` 条 / `512K` 字符总预算，单段上限 `4096` 字符）。窗口拖拽或分栏调整时，只要新 `maxWidth` 仍落在有效区间内即可直接命中，跳过整段重新断行；同时协同 `Measure`（`512` 项）、单行宽度（`1024` 项）与行级光标簇几何（`256` 项 / `256K` 字符预算）缓存，显著降低编辑器与长列表布局耗时。
   - **`O(N)` 线性换行**：简单脚本段落通过单遍预计算累积前缀进宽数组（`cumAdvances`），在 `O(1)` 内读取任意子串宽度，线性时间内完成西文词边界与 CJK 字符级换行及超长词按码点安全切分；复杂脚本与负字距/正字距字体采用增量快路径配合临界精确测量与回溯保护，兼顾吞吐与排版准确度。
5. **`SkiaTypefaceCache`（自定义字体与脚本感知回退）**：优先检索应用通过 `MacFontRegistry` 注册的内存/流式自定义字体（TTF/OTF/TTC/WOFF，支持别名与字重/斜体覆写），再按平台与脚本执行分级回退（Windows 覆盖 `SF Pro`、`Segoe UI Variable`、`Microsoft YaHei UI`、`Yu Gothic UI`、`Malgun Gothic`、`SF Mono`、`Cascadia Mono`、`Segoe UI Emoji`；Linux 覆盖 `SF Pro`、`Inter`、`Noto Sans CJK SC/JP/KR`、`JetBrains Mono`、`Noto Color Emoji`）。主字体映射 LRU（默认 `512` 项）与单码点回退 LRU（默认 `512` 项）分开管理，采用规范脚本探测字符（`'中'` / `'あ'` / `'한'` / `'😀'`）隔离探测以避免生僻字污染主字体槽，并通过全局原生句柄引用计数池保障并发淘汰安全。

### 3.3 Skia 缓存治理、Liquid Glass 着色器与亚像素适配

`SkiaResourceCaches` 为所有 `SkiaMacCanvas` 实例提供统一的进程级原生资源治理，所有高频资源均采用**有界 LRU + 引用计数租约（Lease）+ 延迟退役宽限队列（Deferred-Retirement Grace Queue，默认 `2000 ms`）**，并在 `SkiaSurfaceHost.Flush()` 帧边界以无锁快路径周期性调用 `TrimExpiredRetirements()`，避免并发淘汰导致原生对象悬空释放；同时提供 `TrimAll()` 与 `ClearAll()` 应对空闲与内存压力场景。

| 缓存 / 渲染模块 | 容量与预算 | 核心机制与性能收益 |
| :--- | :--- | :--- |
| **`SquirclePathCache`** | 默认 `256` 项 LRU | 以原点归一化坐标与 `0.25 DIP` 量化步进缓存 Apple G² 连续曲率超椭圆 `SKPath`，结合 `CopyTranslatedTo` / `AddTranslatedTo` 零分配平移复用 |
| **`SkiaShadowBitmapCache`**（含 **9-Slice 阴影缓存**） | 默认 `64` 项 / **`32 MiB`** 预算（最高 `3.0x` HiDPI，`0.25x` 量化） | 同时支持精确尺寸单四边形外投影贴图与 **9-Slice 九宫格阴影缓存（`NineSliceShadowKey`）**：将圆角投影紧凑栅格化为四角 + `4 DIP` 中心切片，使不同尺寸的卡片、弹窗和按钮复用同一张阴影纹理，大幅削减内存占用与每帧高斯模糊开销 |
| **`SkiaGradientShaderCache`** | 默认 `256` 项 LRU（带租约与延迟退役） | 按 `0.5 DIP` 量化矩形、`0.001` 步进归一化几何与值相等规范色标缓存线性与径向 `SKShader`，消除按钮、高光边框与图表高频重建着色器的分配开销 |
| **`SkiaBlurFilterCache`** & **`FrostedGrainShaderCache`** | 滤镜默认 `64` 项；微噪点 `128×128` 预烘焙贴图（`1.0x–4.0x` 按 `0.25x` 逆缩放分桶） | 按量化模糊半径缓存高斯 `SKImageFilter` / `SKMaskFilter`；`Balanced` 模式下背景模糊执行 `0.5x` 半分辨率降采样，`PowerSaver` 模式跳过多遍模糊；预烘焙 Perlin 分形微噪点按 DPI 逆向分桶，确保高分屏颗粒保持 1 物理像素锐度 |
| **`SkiaFontCache`** | 默认 `256` 项 LRU | 复用配置完成的 `SKFont` 及预计算 `SKFontMetrics`，并协同 `SuppressLcdSubpixel()` 控制透明层与矢量导出时的抗锯齿模式 |
| **`SkiaImageCache`** & **`SkiaAnimatedImageDecoder`** | 默认 `128` 项 / **`192 MiB`** 字节预算（`MaxCacheBytes` 可动态调优，最低 `64 KiB`） | 锁外解码避免阻塞渲染线程；支持 **EXIF 自动方向校正（`SKEncodedOrigin`）**、基于 `SKCodec.GetScaledDimensions` 的**按需降采样解码**与可变 BGRA 缓冲按 `PixelVersion` 就地更新；`SkiaAnimatedImageDecoder` 支持 GIF、动图 WebP 与纯 C# 分块解析的**流式 APNG**（单块复用 BGRA 缓冲逐帧合成，支持 `acTL`/`fcTL`/`fdAT` 与完整 Dispose/Blend 算子），避免长动图撑爆内存 |
| **`SkiaLiquidGlassShader`**（SkSL 折射光晕边缘） | 单次懒编译 `SKRuntimeEffect` | 基于圆角矩形解析 SDF 与法线梯度计算 macOS 26 Tahoe 风格光学内斜角折射边缘（`2.5–5.8 DIP` 带、左上主高光 + 右下内反射 + 边缘色散），由 `MacConfig.LiquidGlassRefractionEnabled` / `LiquidGlassRefractionStrength` 控制；大面积玻璃表面仅对裁剪边界描边以跳过内部片元计算，并在 `PowerSaver` 或不支持 SkSL 的环境自动优雅降级 |

- **动态 DPI 缓存失效（`SkiaResourceCaches.OnDpiScaleChanged`）**：框架自动订阅 `MacConfig.DpiScaleChanged`；当跨显示器拖拽或系统缩放倍率变化 `>= 0.05` 时，自动清理 DPI 敏感的阴影位图、字体、渐变着色器、文本测量缓存并修剪模糊滤镜退役队列，且不中断正在持有的原生租约。
- **平台 LCD 亚像素几何探测（Win32 ClearType & Linux `Xft.rgba`）**：
  - `SkiaSurfaceHost.ResolveEffectivePixelGeometry(bool requiresPerPixelAlpha)` 在 `MacConfig.PreferredSubpixelGeometry == MacSubpixelGeometry.Auto` 时调用平台注册的 `PlatformPixelGeometryDetector`；
  - **Windows（`Win32Window`）**：通过 `SystemParametersInfoW` 读取 `SPI_GETFONTSMOOTHING`、`SPI_GETFONTSMOOTHINGTYPE`（ClearType）和 `SPI_GETFONTSMOOTHINGORIENTATION`（RGB / BGR），并响应 `WM_SETTINGCHANGE` 动态更新；
  - **Linux（`X11Window`）**：解析 X11 `RESOURCE_MANAGER` 中的 `Xft.rgba` / `*Xft.rgba` 配置，映射 `rgb` / `bgr` / `vrgb` / `vbgr` / `none` 到对应 `SKPixelGeometry`；
  - **透明合成防彩边**：对 Mica / Acrylic / 透明 ARGB 窗口、非不透明 `SaveLayer` 及矢量 SVG / PDF 导出自动切换为 `SKPixelGeometry.Unknown`（`SkiaFontCache.SuppressLcdSubpixel()`），避免透明边缘出现 RGB 彩边伪影。

### 3.4 多格式离屏导出（`SkiaSnapshotExporter`）

`SkiaSnapshotExporter` 配合核心库中的 `MacImageExportFormat`、`MacPdfPage` 与 `MacPdfMetadata` 提供统一的离线高分屏截图与矢量文档输出能力，既服务于无头视觉回归测试，也支持应用直接导出报表、海报与界面快照：

| 导出类别 | 核心 API | 底层实现与关键约束 |
| :--- | :--- | :--- |
| **多格式光栅图像（`PNG` / `WebP` / `JPEG`）** | `RenderToPngBytes` / `RenderToPngFile`、`RenderToEncodedBytes` / `RenderToStream` / `RenderToFile` | 基于离屏软件 `SKSurface` 按 `dpiScale` 缩放渲染并编码，支持 `MacImageExportFormat.Png` / `Webp` / `Jpeg` 与 `1..100` 质量参数；单边物理像素上限为 `MaxSnapshotDimensionPx = 16384`，防止整数溢出与失控内存分配 |
| **矢量 SVG 文档** | `RenderToSvgBytes` / `RenderToSvgString` / `RenderToSvgFile` | 通过 **`SKSvgCanvas.Create`** 直接将 `IMacCanvas` / `IMacVectorCanvas` 绘制回调输出为 UTF-8 可无损缩放 SVG 标记 |
| **多页矢量 PDF 文档** | `RenderToPdfBytes` / `RenderToPdfStream` / `RenderToPdfFile` | 通过 **`SKDocument.CreatePdf`** 逐页调用 `BeginPage` / `EndPage` 生成单页或多页矢量 PDF，支持 `MacPdfMetadata`（标题、作者、主题、关键词、创建者与矢量降级光栅化 `RasterDpi`，默认 `144 DPI`）；异常中止时自动 `Abort()` 保障资源完整释放 |

在导出 SVG 与 PDF 期间，`SkiaSnapshotExporter` 会自动进入 `SkiaFontCache.SuppressLcdSubpixel()` 作用域，禁用屏幕相关的 LCD 亚像素渲染，保证导出文档在不同显示器和打印介质上的清晰度一致。

### 3.5 窗口形变流程：`MacGenieMeshCalculator` 与 `MacGenieEffectRenderer`

实验性 macOS 神奇最小化 / 恢复效果同样遵循“核心纯数学 + Skia 光栅 + 平台叠加”三层解耦：

1. **核心数学求解（`MacUI.Sharp.Abstractions.MacGenieMeshCalculator`）**：纯 C# 求解 2 阶段升余弦 S 曲线漏斗几何，支持四向任务栏（`MacDockEdge`），通过 `BuildTriangleMesh(...)` 生成行优先索引三角网格（`positions`、`texCoords`、`indices`、`opacity`），可在无 GPU 环境下进行确定性单元测试。
2. **Skia 纹理网格渲染（`MacUI.Sharp.Skia.MacGenieEffectRenderer`）**：利用 `SKVertices.CreateCopy` + `SKCanvas.DrawVertices` 将窗口截图纹理贴合至变形三角网格，并同步绘制随进度柔和衰减的变形轮廓投影；提供 `RenderFrameToBitmap` 直接覆写复用预乘 BGRA32 位图，消除每帧内存分配。
3. **平台透明叠加呈现**：由 `Win32GenieAnimator`（`WS_EX_LAYERED` + `UpdateLayeredWindow`）与 `X11GenieAnimator`（32-bit ARGB `override_redirect` + `XPutImage`）以 60–120 FPS 驱动呈现。

---

## 4. Series 0.8 核心引擎 V1.0 架构

Series 0.8 在保持核心库零原生依赖与 NativeAOT 零反射的前提下，系统性地补齐了现代桌面 UI 框架的五大核心引擎子系统，使事件传播、离屏透明合成、声明式动效与样式、全局悬停提示及复合单行文本编辑拥有统一且可测的架构底座。

### 4.1 统一路由事件系统（`MacRoutedEvent<TArgs>`：Tunnel / Bubble / Direct）

位于 `MacUI.Sharp.Input` 的统一路由事件系统为可视化树提供强类型、零反射且兼容 NativeAOT 的事件传播机制：

- **强类型事件令牌与策略**：通过 `MacRoutedEvents.Register<TArgs>(name, strategy, ownerType)` 注册不可变的 `MacRoutedEvent<TArgs>` 描述符，支持三种传播策略（`MacRoutingStrategy`）：
  - **`Tunnel`（隧道预览）**：自视觉树根节点自顶向下遍历至 `OriginalSource`，用于容器/窗口在子控件消费前统一拦截输入（如 `MacRoutedEvents.PreviewPointerPressed`、`PreviewKeyDown`）；
  - **`Bubble`（冒泡传播）**：自源节点沿 `Parent` 链自底向上回传至根，用于通用交互响应与命令上浮（如 `PointerPressed`、`KeyDown`、`Click`）；
  - **`Direct`（直达目标）**：仅在源节点本地派发（如 `GotFocus`、`LostFocus`）。
- **处理器注册与快照安全派发**：`MacElement` 提供 `AddHandler<TArgs>(routedEvent, handler, handledEventsToo)`、`RemoveHandler` 与 `RaiseEvent(MacRoutedEventArgs)`。`MacPointerRoutedEventArgs` / `MacKeyRoutedEventArgs` 将 `Handled` 属性直接与底层 `MacPointerEventArgs` / `MacKeyEventArgs` 同步；当某节点置位 `Handled = true` 时，后续处理器默认跳过，除非注册时显式指定 `handledEventsToo: true`。派发过程对每层处理器列表取快照遍历，避免回调中动态增删处理器导致集合修改异常。
- **输入绑定、和弦手势与事务撤销协同**：路由事件与 `MacKeyBinding`、`MacMouseBinding`、`MacKeyChord` / `MacChordGestureRouter`（支持 `Ctrl+K, Ctrl+C` 等两步和弦及 Apple 修饰符符号解析）、`MacUndoHistory`（基于 `IMacUndoableAction` / `MacCompositeUndoAction` 的原子事务与异常回滚）及 `MacDispatcherTimer` / `ShowDialogAsync<TResult>` / `MacShutdownMode` 协同构成完整的桌面应用交互内核。

### 4.2 组合不透明度离屏合成（`SaveLayer` Group Opacity）

在传统逐节点乘算透明度的渲染方式中，若半透明容器内存在重叠子元素，子元素间会出现相互透叠的伪影（Double-Blending）。Series 0.8 在 `MacElement.Render(IMacCanvas)` 中引入了分层离屏合成机制：

- **复合容器自动离屏层 vs. 叶子节点零开销快路径**：当且仅当元素满足 `_opacity < 0.999f && _children.Count > 0` 时，`MacElement.Render` 在绘制自身与子树之前调用 `canvas.SaveLayer(layerOpacity, Bounds)`（由 Skia 渲染API 创建离屏合成层并在 `finally` 中配对 `canvas.Restore()`），将整棵子树先按不透明内容合成到离屏缓冲，再以统一组不透明度一次性混合到主画布；叶子控件（`_children.Count == 0`）仍沿用零离屏层快路径直接缩放画刷 alpha。
- **防双重乘算守卫（`IsInOpacityLayer`）**：进入 `SaveLayer` 时以线程级字段 `_opacityLayerThreadId` 标记当前托管线程。子树内部调用 `EffectiveOpacity` 向上遍历祖先链时，会自动跳过当前正在执行组离屏合成的祖先 `_opacity`，避免容器透明度在离屏层内部被重复乘算，同时完整保留更外层非图层祖先透明度以及禁用态统一衰减（`0.45f`）。

### 4.3 声明式动画故事板与代码优先样式表（`MacStoryboard` & `MacStyleSheet`）

#### 声明式时间轴编排（`MacStoryboard`，`MacUI.Sharp.Animation`）
- **核心组成**：以统一接口 `IMacAnimation` 为基石，配合泛型属性动画 `MacPropertyAnimation<T>`、规范化 `[0..1]` 关键帧 `MacKeyFrame<T>(Progress, Value, Easing)` 以及零反射 NativeAOT 安全的 **`MacInterpolators`**（内置 `float`、`double`、`int`、`MacColor`、`MacPoint`、`MacSize`、`MacRect`、`MacThickness` 与 `MacTransform2D` 插值器）。
- **并行与顺序编排**：`MacStoryboard` 支持 `MacStoryboardMode.Parallel`（并行）与 `MacStoryboardMode.Sequential`（顺序）。在顺序模式下，借助内部 `IMacOverflowAnimation` 接口将前一段动画在帧末多出的剩余时间 `unusedDeltaSeconds` 精确结转给下一段动画，确保多阶段衔接丝滑无帧漂移。
- **时钟联动与无障碍降级**：`Begin(AnimationClock?)` 自动挂接全局动画时钟并在完成、`Stop()` 或 `Dispose()` 时自动解绑；`Pause()` 会立即解除时钟注册以便按需渲染进入 0% CPU 休眠；当 `MacConfig.ReduceMotion == true` 或 `!MacConfig.AnimationEnabled` 时自动调用 `CompleteImmediately()` 瞬时收敛至终态，亦支持传入 `null` 时钟通过 `Step(deltaSeconds)` 进行确定性无头单测。

#### 品牌 OKLCH 主题与代码优先样式表（`MacStyle` / `MacStyleSheet`，`MacUI.Sharp.Theme`）
- **品牌级 OKLCH 主题派生**：`MacTheme.CreateCustom` 与 `MacTheme.CreateFromHex` 基于感知均匀的 OKLCH 色彩空间从任意品牌主色自动生成协调的浅色/深色语义色板，并支持不可变链式定制 `WithFontFamily`、`WithFontScale` 与 `WithOverrides`。
- **零反射样式规则与作用域层叠**：`MacStyle` 按可选样式类名（`SelectorClass`）与目标元素类型（`TargetType` / `MatchDerivedTypes`）匹配节点，通过强类型委托 `Set<TElement>(Action<TElement>)` 应用属性而完全不依赖反射；`MacStyleSheet` 维护有序规则列表，并通过**显式迭代栈前序遍历（`ApplyToSubtree`）**替代递归，避免深层视觉树发生栈溢出。
- **自动重算时机**：`MacElement` 暴露 `Classes`（`AddClass` / `RemoveClass` / `ToggleClass` / `HasClass`，忽略大小写匹配）与节点作用域 `StyleSheet`；当挂载样式表、元素挂入视觉树（`OnAttachedToVisualTree`）或动态增删样式类时，框架自动沿祖先链自顶向下重算匹配的样式规则。

### 4.4 全局工具提示调度服务（`MacTooltipService`）

`MacUI.Sharp.Overlay.MacTooltipService` 挂载在 `MacWindowRoot.TooltipService` 上，为普通控件（`MacElement.Tooltip` / `TooltipShortcut` / `TooltipPlacement`）以及复合控件子项（如 `MacIconButton.TooltipText`、`MacStatusBarItem.Tooltip`）提供统一的 macOS 风格悬停提示协调：

- **4 态状态机与热切换窗口**：内部维护 `Hidden`、`PendingShow`、`Visible` 与 `Hiding` 四个状态，协调冷启动延迟（`ShowDelaySeconds = 0.45s`）、淡出时长（`HideDelaySeconds = 0.10s`）与**热切换宽限窗口（`WarmWindowSeconds = 0.30s`）**——当提示气泡已显示或刚淡出仍在热窗口内时，鼠标移至相邻带提示控件将立即零延迟切换，提供媲美原生 macOS 工具栏的连续浏览手感。
- **逐项解析与智能视口避让**：指针移动时沿命中元素的 `Parent` 链向上调用可重写的 `MacElement.ResolveTooltipText(windowPoint, out shortcut)`，使状态栏、工具栏等复合控件按鼠标坐标返回子项级提示；布局气泡时根据 `MacTooltipPlacement`（`Auto` / `Top` / `Bottom` / `Left` / `Right`）与视口边界自动翻转并钳制安全边距，防止裁切。
- **零空闲 CPU 与防孤儿清理**：通过 `GetNextWakeDelaySeconds()` 无缝接入窗口按需休眠机制（仅在淡入/淡出期间申请连续帧，冷启动等待期间申请单次精确超时唤醒，稳态显示或隐藏时返回 `null`）；并在指针按下、按键、窗口失活及元素卸载/隐藏（`OnElementDetached`）时即时关闭气泡，杜绝孤儿浮层。

### 4.5 共享单行文本编辑内核（`MacSingleLineEditCore`）

`MacUI.Sharp.Text.MacSingleLineEditCore` 将单行文本编辑的交互状态机从具体控件绘制逻辑中彻底剥离，为各类单行复合输入控件提供单一真相源（Single Source of Truth）：

- **Unicode 安全与完整编辑原语**：整合 `MacGraphemeCluster`（UAX #29 扩展字素簇原子光标步进、前/后向删除、按字素簇边界执行 `MaxLength` 截断）、`MacTextSelection`（有向选区与按词边界跳转）、`MacUndoRedoStack<T>`（默认 100 步有界撤销/重做）、`IsReadOnly` 保护、单行换行符/控制字符清洗、跨平台 `IMacClipboard` 快捷键（`Ctrl/⌘+C/X/V/A/Z/Y`），以及完整的 CJK IME 预编辑与分句下划线状态（`ImePreeditText`、`ImePreeditCursorIndex`、`ImeClauses`）。
- **跨控件行为一致性**：由 `MacAutoCompleteBox`、`MacEditableComboBox`、`MacTagInput` 与 `MacCommandPalette` 共同复用，与增强型 `MacTextField`（支持密码显隐、一键清空与富 IME 分句下划线）保持完全一致的多语种输入、选区与快捷键体验，同时可在无头测试中独立验证所有编辑边界条件。

---

## 5. 端到端跨平台无障碍架构（Win32 UIA & Linux AT-SPI2）

`V0.8-RC4` 完成了从核心语义树到 Windows UI Automation 与 Linux AT-SPI2 桌面的端到端无障碍闭环，同时严格保持核心库零原生依赖与 `.NET 8–11` NativeAOT / Trimming 零警告兼容。

```mermaid
flowchart LR
    Controls["125+ 控件与视觉树<br/>100% 语义 MacAccessibilityRole<br/>&amp; 非空 GetAccessibilityName()"] --> Builder["MacAccessibilityTreeBuilder<br/>IMacAccessibilityProvider / ActionProvider<br/>稳定 RuntimeId · 视觉 Z 序 · 模态隔离<br/>12 类复合/虚拟化控件虚拟子节点"]

    Builder -->|"Windows (WM_GETOBJECT)"| WinUia["Win32AccessibilityProvider<br/>net48 内置 COM / net8+ ComWrappers vtable<br/>Invoke·Toggle·Value·RangeValue + 7 深度模式<br/>UiaClientsAreListening() 守卫 + UiaRaise*<br/>TTL 快照缓存"]
    Builder -->|"Linux (X11 / Wayland)"| LinuxAtSpi["LinuxAccessibilityBridge<br/>AT-SPI2 角色/状态集 &amp; 对象路径投影<br/>动态 libdbus-1.so.3 真实 D-Bus 注册<br/>实时 org.a11y.atspi.Event.* 信号发射<br/>无头/无总线安全离线回退"]

    WinUia --> WinSR["Windows 旁白 (Narrator) / NVDA / Inspect"]
    LinuxAtSpi --> LinuxSR["Linux Orca / AT-SPI2 Registry"]
```

### 5.1 核心无障碍树构建与虚拟子节点（`MacAccessibilityTreeBuilder`）

`MacAccessibilityTreeBuilder` 位于 `MacUI.Sharp.Core`，在窗口挂载时绑定至 `IPlatformWindow.AccessibilityProvider`，同时实现 `IMacAccessibilityProvider`（树构建、坐标命中、焦点查询）与 `IMacAccessibilityActionProvider`（辅助技术交互动作派发）：

1. **100% 控件语义角色与名称覆盖**：全部 125+ 控件均提供语义准确的 `MacAccessibilityRole` 与非空 `GetAccessibilityName()`（支持通过 `AccessibilityName`、`AccessibilityHelpText` 显式覆写，并结合 `GetAccessibilityValue()` 与 `GetAccessibilityCheckedState()` 汇报实时状态）。
2. **稳定 `RuntimeId`、视觉 Z 序与模态隔离**：通过 `ConditionalWeakTable<MacElement, RuntimeIdBox>` 为每个视觉元素分配无内存泄漏的稳定正整数 `RuntimeId`；遍历子节点时与绘制 Z 序保持一致，命中测试（`HitTestAccessibilityNode`）依次尊重 `PopupLayer`、`FeedbackOverlay` 与模态 `ActiveOverlay` 的交互隔离，并自动计入 `RenderTransform` 逆变换与滚动容器裁剪。
3. **12 类复合与虚拟化控件的虚拟子节点（Virtual Child Nodes）**：对于采用自绘或虚拟化项池而不存在独立子 `MacElement` 的 12 类核心集合/导航控件——**`MacDataGrid`、`MacTreeView`、`MacTreeDataGrid`、`MacListView`、`MacVirtualListView`、`MacCollectionView`、`MacTabView`、`MacTabStrip`、`MacMenuBar`、`MacContextMenu`、`MacSegmentedControl` 与 `MacSidebar`**——`MacAccessibilityTreeBuilder` 在快照构建阶段动态生成细粒度虚拟 `MacAccessibilityNode` 子节点（覆盖表格行列与单元格、树层级节点、虚拟化列表/网格项、标签页项、菜单项、分段项与侧边栏导航项），使屏幕阅读器无需控件展开全量物理节点即可直接定位、朗读、选中、展开折叠或激活具体子项。

### 5.2 Windows Win32 UI Automation 后端（`Win32AccessibilityProvider`）

`Win32AccessibilityProvider` 在 `Win32Window` 处理 `WM_GETOBJECT`（`UiaRootObjectId = -25`）时向 Windows UI Automation 暴露窗口根提供程序及子片段树：

- **双轨 COM 互操作（`net48` 内置 COM + `.NET 8–11` NativeAOT `ComWrappers`）**：实现 `IRawElementProviderSimple`、`IRawElementProviderFragment` 与 `IRawElementProviderFragmentRoot`；在 `.NET Framework 4.8` 下复用经典内置 COM 封送，在 `.NET 8–11` 下采用**零反射 `ComWrappers` 手动非托管 vtable**，确保 `PublishAot=true` 下与 Narrator / NVDA / Inspect 完整互通。
- **全套基础与深度 UIA 控件模式（Deep UIA Patterns）**：在 `Invoke`、`Toggle`、`Value` 与 `RangeValue` 基础上，完整实现 **`Selection`**、**`SelectionItem`**、**`ExpandCollapse`**、**`Scroll`**、**`Grid`**、**`GridItem`** 与 **`Text`** 七大深度 UIA 模式，精准对应集合选择、树节点展开折叠、滚动视口百分比控制、数据表格行列坐标查询以及文本编辑器内容与选区读取。
- **实时 `UiaRaise*` 事件广播、`UiaClientsAreListening()` 快速守卫与 TTL 快照缓存**：
  - 在焦点变更、属性值变更、选区/展开态变化及视觉树结构更新时通过 `uiautomationcore.dll` 发射实时 `UiaRaise*` 通知；
  - 所有事件构造均前置 **`UiaClientsAreListening()` 快速守卫**，在未运行屏幕阅读器或 UIA 自动化客户端时零分配短路；
  - 引入基于生存时间（**TTL**）的无障碍树快照缓存，平滑吸收 UIA 客户端高频连续导航与属性查询，防止重复遍历视觉树影响 UI 线程响应与 Skia 渲染API 帧率。

### 5.3 Linux AT-SPI2 D-Bus 桥接后端（`LinuxAccessibilityBridge`）

`LinuxAccessibilityBridge` 同时服务于 Linux X11 与原生 Wayland 窗口宿主，将核心无障碍树桥接至桌面 AT-SPI2 生态：

- **规范 AT-SPI2 投影与动态 `libdbus-1.so.3` 注册**：将 `MacAccessibilityNode` 投影为不可变 `AtSpiAccessibleNode`（映射规范 AT-SPI2 角色名、状态集 `visible` / `showing` / `enabled` / `sensitive` / `focusable` / `focused` / `checkable` / `checked` 等，以及 `/org/a11y/atspi/accessible/{runtimeId}` D-Bus 对象路径）；运行时通过**动态加载 `libdbus-1.so.3`** 连接系统无障碍总线完成真实 D-Bus 应用注册与对象树导出，无需编译期硬链接系统库且完全兼容 NativeAOT。
- **实时 `org.a11y.atspi.Event.*` 信号发射与安全离线回退**：焦点切换、控件状态变更、属性值更新与选区变动时实时发射对应的 `org.a11y.atspi.Event.*` D-Bus 信号，供 Orca 等 Linux 屏幕阅读器即时播报；在无头 CI、最小化容器或缺失 `AT_SPI_BUS_ADDRESS` / `DBUS_SESSION_BUS_ADDRESS` / `libdbus-1.so.3` 的环境中自动切换至**安全离线回退模式**，窗口主流程不受任何阻塞或异常影响，且仍支持通过 `BuildSnapshot()` 与 `ExportSummary()` 进行确定性无障碍树断言测试。

---

## 6. 多目标框架编译与 `.NET 4.8` 兼容层

MacUI.Sharp 面向桌面端使用，严格支持 `.NET Framework 4.8` 及 `.NET 8–11` 共 5 个目标框架：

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
| 中央包版本管理 | `Directory.Packages.props` | 全局锁定 `SkiaSharp 3.119.4`、`HarfBuzzSharp.NativeAssets.* 8.3.1.5`、`Avalonia.Angle.Windows.Natives` 与 `xunit.v3.mtp-v1 3.2.2`，避免多项目版本漂移 |

### `.NET 4.8` 编码红线（贡献者须知）

在编写或修改任何框架代码时，需始终遵守以下跨 TFM 规范：

- 使用 `MathHelper.Clamp` / `MathHelper.Cbrt` / `MathHelper.Lerp`，禁止裸调 `Math.Clamp` / `Math.Cbrt`。
- 字符串不区分大小写包含判断使用 `str.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0`，禁止使用 `string.Contains(string, StringComparison)`。
- 字符串切片使用 `Substring(...)`，禁止在 `net48` 代码路径中使用 `str[..n]` 范围索引语法。
- 禁止在未加 `#if NET5_0_OR_GREATER`（或 `#if NET8_0_OR_GREATER`）保护时调用 `HashCode.Combine`、`Dictionary.GetValueOrDefault` 或 `Collection.TryAdd`。

---

## 7. 目录结构概览

```text
MacUI.Sharp/
├── Directory.Build.props          # 全局目标框架（net48;net8.0–11.0）、Nullable、LangVersion 与 net48 引用程序集配置
├── Directory.Packages.props       # 中央 NuGet 版本管理
├── global.json                    # 配置 Microsoft.Testing.Platform 测试运行器
├── MacUI.Sharp.sln                # 完整解决方案文件
├── src/
│   ├── MacUI.Sharp/               # 核心纯托管 UI 框架
│   │   ├── Abstractions/          # IMacCanvas, IMacVectorCanvas, IMacCanvasSnapshotProvider, IMacTextMeasurer, IMacTextShaper, IMacAccessibilityProvider, IMacAccessibilityActionProvider, IMacStreamingAnimatedImageDecoder, IMacTrayIcon, WindowTransitions, RenderBackend
│   │   ├── Animation/             # SpringParameters, MacSprings, SpringAnimation, EasingCurves, AnimationClock, MacStoryboard (MacPropertyAnimation<T> / MacKeyFrame<T> / MacInterpolators)
│   │   ├── Binding/               # MacObservableProperty<T>, MacObservableList<T>, MacRelayCommand, MacValidator<T>, MacBindingScope
│   │   ├── Compatibility/         # CompilerPolyfills, MathPolyfills (MathHelper)
│   │   ├── Controls/              # 125+ 苹果风格原生控件（100% 语义无障碍；含 MacWebView / MacDateTimePicker / MacTabStrip / MacCollectionView 等）
│   │   ├── Core/                  # MacElement (脏标志/SaveLayer 组合透明/Classes/StyleSheet), MacAccessibilityTreeBuilder (含虚拟子节点), MacUndoHistory, MacTextMetrics, MacDirtyRectTracker, MacRenderCullContext
│   │   ├── Data/                  # MacVirtualizingViewport, MacSelectionModel
│   │   ├── Design/                # OklchColor, OklchColorMath, MacDynamicColor
│   │   ├── Facades/               # MacAppBuilder, MacConfig, MacDispatcher, MacDispatcherTimer, MacEventHub, MacFeedback, MacFileDialog, MacWindowManager
│   │   ├── Graphics/              # DrawRecord, RecordingCanvas (IMacCanvas + IMacVectorCanvas 无头断言画布)
│   │   ├── Input/                 # FocusManager, PointerRouter, MacRoutedEvent<TArgs>, MacInputBindings (MacKeyChord / MacChordGestureRouter), MacDragDropManager, MacHotkeyManager
│   │   ├── Layout/                # MacStackPanel, MacGrid (可观察轨道), MacGridSplitter, MacCanvas, MacDockPanel, MacWrapPanel, MacUniformGrid, MacViewbox, MacResizablePane, MacSplitView, MacScrollViewer
│   │   ├── Localization/          # MacLocalization 多语言引擎 (JSON 词典 / CLDR 复数规则 / 区域文化回退链)
│   │   ├── Overlay/               # MacPopupLayer, PopupPositioner, MacTooltipService
│   │   ├── Platform/              # PlatformInfo 运行时 OS 检测
│   │   ├── Primitives/            # 几何/画刷/描边/混合模式/2D矩阵原语、MacImageSource、MacExportPrimitives (MacImageExportFormat / MacPdfPage / MacPdfMetadata)
│   │   ├── Text/                  # MacUnicodeBiDi (UAX #9), MacGraphemeCluster (UAX #29), MacSingleLineEditCore, MacFontRegistry, MacFormattedText, MacTextSelection, MacUndoRedoStack<T>
│   │   └── Theme/                 # MacTheme (OKLCH 品牌派生 / WithOverrides), MacStyle, MacStyleSheet, MacSystemColors, MacTypography, ControlSizeMetrics
│   ├── MacUI.Sharp.Desktop/       # 一键桌面聚合包（Metapackage：聚合 Core + Skia + Win32 + Linux）
│   ├── MacUI.Sharp.Skia/          # SkiaMacCanvas, SkiaHarfBuzzTextShaper, SkiaTextMeasurer, SkiaTypefaceCache, SkiaResourceCaches (Squircle/9-Slice 阴影/渐变着色器/模糊/字体/微噪点), SkiaImageCache, SkiaAnimatedImageDecoder, SkiaLiquidGlassShader, SkiaSurfaceHost, MacGenieEffectRenderer, SkiaSnapshotExporter
│   ├── MacUI.Sharp.Win32/         # Win32 宿主、Imm32 IME、OLE 拖拽、Win32TrayIcon、IOsPopupWindow、Win32GenieAnimator、ClearType 亚像素探测、Win32AccessibilityProvider (UIA 深度模式 / UiaRaise* / TTL 缓存) 与自愈式 ANGLE/WGL/Vulkan/DIBSection 呈现器
│   └── MacUI.Sharp.Linux/         # Linux X11 & 原生 Wayland (32 个 wl_interface) 宿主、非阻塞 XDG Portal、双向 Xdnd v5、XIM / zwp_text_input_v3 IME、D-Bus SNI LinuxTrayIcon、X11GenieAnimator、Xft.rgba 亚像素探测、LinuxAccessibilityBridge (libdbus-1.so.3 AT-SPI2 D-Bus & 实时信号) 与呈现器
├── samples/
│   └── MacUI.Sharp.Demo/          # 14 页中英文示例程序（125+ 控件 + 342 矢量图标 + Genie/Retina 截图与实机冒烟）
├── tests/
│   └── MacUI.Sharp.Tests/         # xUnit v3 自动化单元测试套件（覆盖 net48 及 net8.0–11.0 全部 5 个目标框架）
└── docs/
    ├── development/               # 架构设计、平台后端、自定义控件开发指南
    ├── usage/                     # 快速上手、统一快捷封装、控件百科、专业控件与 Genie、主题与 Liquid Glass、企业级数据与图表
    └── help/                      # 常见问题与排错手册
```

---

## 延伸阅读

- [性能模式、帧率解锁与渲染优化](../usage/performance-and-frame-rate.md)
- [平台后端与 GPU 降级深度解析](./platform-backends.md)
- [自定义苹果风格控件开发指南](./custom-controls.md)
- [主题系统与 Liquid Glass 材质指南](../usage/theming-and-liquid-glass.md)
