# MacUI.Sharp 架构设计指南

本文介绍 **MacUI.Sharp（V0.6-RC4）** 的整体分层设计、可视化元素树与两阶段布局流程、分层渲染API契约（`IMacCanvas` / `IMacVectorCanvas` / `IMacCanvasSnapshotProvider`）、Unicode 国际文本与 HarfBuzz 排版栈、Skia 多级缓存与资源治理、多格式离屏导出、`.NET Framework 4.8` 及 `.NET 8–11` 多目标编译与 NativeAOT / Trimming 方案，以及仓库目录结构。

---

## 1. 分层架构总览

MacUI.Sharp 采用单向依赖的分层结构，将 **控件逻辑与视觉主题**、**SkiaSharp 渲染API实现** 和 **操作系统窗口宿主** 彻底解耦，使核心库在没有桌面窗口和 GPU 的 CI 环境中也能独立完成布局、文本逻辑与绘制断言测试。

```mermaid
flowchart TB
    App["应用层 / 官方示例程序<br/>(MacUI.Sharp.Demo · 14 页 / 125 控件)"]

    subgraph Core["核心 UI 框架层 (MacUI.Sharp)"]
        Controls["MacUI.Sharp.Controls<br/>125 个仿 macOS 控件 + 342 矢量图标 (MacIconCatalog) + MacForm"]
        Layout["MacUI.Sharp.Layout &amp; Input &amp; Overlay<br/>Stack / Grid / Dock / SplitView / Scroll / PopupLayer / IOsPopupWindow / DragDrop / Focus"]
        Element["MacUI.Sharp.Core &amp; Binding &amp; Data<br/>MacElement 生命周期/RenderTransform/ZIndex / ICommand/MacBindingScope/INotifyDataErrorInfo / 虚拟化"]
        TextCore["MacUI.Sharp.Text<br/>MacUnicodeBiDi (UAX #9) / MacGraphemeCluster (UAX #29) / MacFontRegistry / MacFormattedText"]
        Design["MacUI.Sharp.Design / Theme / Animation / Localization<br/>OKLCH 色彩 / Classic &amp; Liquid Glass / 弹簧物理 / MacLocalization"]
        Abs["MacUI.Sharp.Abstractions &amp; Primitives<br/>IMacCanvas / IMacVectorCanvas / IMacCanvasSnapshotProvider / IMacTextMeasurer / IMacTextShaper / MacImageExportFormat"]
        Graphics["MacUI.Sharp.Graphics<br/>RecordingCanvas (IMacCanvas + IMacVectorCanvas 无头断言画布)"]
    end

    subgraph Skia["矢量与光栅渲染层 (MacUI.Sharp.Skia)"]
        SkiaCanvas["SkiaMacCanvas &amp; 文本排版栈<br/>SkiaHarfBuzzTextShaper (GPOS/缓冲池) / SkiaTextMeasurer (区间缓存/O(N)换行) / SkiaTypefaceCache"]
        SkiaCache["SkiaResourceCaches &amp; 着色/媒体缓存<br/>Squircle / 9-Slice 阴影 / 渐变着色器 LRU / 192 MiB SkiaImageCache (EXIF/降采样/流式 APNG) / SkiaLiquidGlassShader (SkSL)"]
        SkiaHost["SkiaSurfaceHost &amp; MacGenieEffectRenderer &amp; SkiaSnapshotExporter<br/>持久 GPU 离屏层 &amp; ClearType/Xft.rgba 亚像素几何 / PNG·WebP·JPEG·SVG·PDF 多格式导出"]
    end

    subgraph Platform["原生桌面宿主层 (MacUI.Sharp.Desktop 一键聚合)"]
        Win32["MacUI.Sharp.Win32<br/>无边框窗口 / Imm32 IME / OLE DragDrop / Win32TrayIcon / IOsPopupWindow / ClearType 亚像素探测<br/>ANGLE EGL(D3D11) → WGL → Vulkan → DIBSection"]
        Linux["MacUI.Sharp.Linux<br/>X11 &amp; 原生 Wayland (xdg_toplevel/wl_seat) / XDG Portal / Xdnd / XIM / Xft.rgba 亚像素探测<br/>WaylandEgl/Shm · EGL → GLX → Vulkan → XPutImage"]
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
| `src/MacUI.Sharp` | `MacUI.Sharp` | 几何与导出原语（`MacImageExportFormat` / `MacPdfPage` / `MacPdfMetadata`）、OKLCH 色彩、主题系统、`MacLocalization`、弹簧动画、脏标志可视化树（生命周期/`RenderTransform`/`ZIndex`）、布局与输入路由、`MacUnicodeBiDi`（UAX #9）、`MacGraphemeCluster`（UAX #29）、`MacFontRegistry`、`MacFormattedText`、分层绘制契约（`IMacCanvas` / `IMacVectorCanvas` / `IMacCanvasSnapshotProvider`）、`IMacTextMeasurer` / `IMacTextShaper` / `IMacStreamingAnimatedImageDecoder`、**125 个控件**、**342 个内置矢量图标（`MacIconGlyph` / `MacIconCatalog`）**、完整 `ICommand` / `INotifyDataErrorInfo` / `MacForm` 与 `RecordingCanvas` | 无（纯托管零原生依赖） | `net48` 下仅编译期引用 `Microsoft.NETFramework.ReferenceAssemblies.net48` |
| `src/MacUI.Sharp.Skia` | `MacUI.Sharp.Skia` | `IMacCanvas` / `IMacVectorCanvas` / `IMacCanvasSnapshotProvider` 的 SkiaSharp 渲染API实现、`SkiaHarfBuzzTextShaper`（OpenType GSUB/GPOS 与缓冲池）、`SkiaTextMeasurer`（宽度有效区间布局缓存与 `O(N)` 换行）、`SkiaTypefaceCache`（自定义字体与 CJK/Emoji 脚本感知回退）、`SkiaResourceCaches`（Squircle、9-Slice 阴影、渐变着色器 LRU、磨砂微噪点与动态 DPI 失效）、`SkiaImageCache`（192 MiB 预算 + EXIF + 降采样）、`SkiaAnimatedImageDecoder`（GIF/WebP/流式 APNG）、`SkiaLiquidGlassShader`（SkSL 折射光晕边缘）、`SkiaSurfaceHost`（亚像素几何与持久 GPU 离屏层）、`MacGenieEffectRenderer` 与 `SkiaSnapshotExporter`（PNG / WebP / JPEG / SVG / 多页 PDF 导出） | `MacUI.Sharp` | `SkiaSharp` + `SkiaSharp.HarfBuzz` + Win32/Linux Skia & HarfBuzz NativeAssets |
| `src/MacUI.Sharp.Win32` | `MacUI.Sharp.Win32` | Windows 原生窗口循环（按需休眠）、`WM_NCCALCSIZE` / `WM_NCHITTEST` 无边框自绘、`Imm32` IME 候选跟随、AOT OLE `IDropTarget`/`DoDragDrop`、`IRichClipboard`、`IAdvancedWindowCapability`、`IOsPopupWindow`、`Win32TrayIcon`、`Win32GenieAnimator`、Per-Monitor V2 DPI、ClearType LCD 亚像素方向探测（`SystemParametersInfoW` + `WM_SETTINGCHANGE`）与 ANGLE/WGL/Vulkan/DIBSection 呈现器 | `MacUI.Sharp`, `MacUI.Sharp.Skia` | `Avalonia.Angle.Windows.Natives` |
| `src/MacUI.Sharp.Linux` | `MacUI.Sharp.Linux` | Linux X11 与真实原生 Wayland（`wl_compositor`/`xdg_toplevel`/`wl_shm`/`wl_egl_window`/`wl_seat`）事件循环、XDG Desktop Portal 文件框、实时 Xdnd 拖拽、XEmbed/SNI `LinuxTrayIcon`、`XIM` UTF-8 IME、`X11GenieAnimator`、X11 `RESOURCE_MANAGER` 中 `Xft.rgba` 亚像素几何探测，以及 WaylandEgl/Shm 与 EGL/GLX/Vulkan/XPutImage 呈现器 | `MacUI.Sharp`, `MacUI.Sharp.Skia` | 系统原生 `libX11` / `libwayland-client` / `libEGL` / `libGL` |
| `samples/MacUI.Sharp.Demo` | `MacUI.Sharp.Demo` | 14 页中英文交互式示例程序（展示全部 125 个控件与 342 图标，支持 `--lang`、`--genie`、`--screenshot-all` 与 `--screenshot-genie`） | 上述核心项目 | 继承自项目引用 |
| `tests/MacUI.Sharp.Tests` | `MacUI.Sharp.Tests` | 覆盖 `.NET Framework 4.8` 及 `.NET 8–11` 全 5 个目标框架的自动化单元测试套件，涵盖色彩、BiDi/字素簇/HarfBuzz 排版、字体测量、脏标志布局、变换与命中、过渡动画、虚拟化、全部 125 个控件、图标库、拖拽与表单校验、Genie 网格、Skia 缓存治理、SkSL/多格式导出与平台回归 | 上述核心项目 | `xunit.v3.mtp-v1` (Microsoft Testing Platform) |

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
3. **视觉树生命周期、对齐 / `ZIndex` 与 2D `RenderTransform`**：
   - `MacElement` 提供 `AttachedToVisualTree` / `DetachedFromVisualTree` 生命周期回调与事件，并在布局阶段支持水平/垂直对齐（`HorizontalAlignment` / `VerticalAlignment`）；
   - 渲染与命中测试均遵循 `ZIndex` 层级排序，并对设置了 2D `RenderTransform` 的节点自动执行正向矩阵变换绘制与逆矩阵精确命中换算。
4. **命中测试、输入路由（含隧道/冒泡）、Popup 焦点闭环与 IME 光标同步**：
   - `HitTest(MacPoint point)` 按 `ZIndex` 与逆序遍历 `Children`，尊重 `IsVisible`、`IsHitTestVisible` 与 2D 逆变换；`MacPopupLayer`、独立 OS 顶层弹窗（`IOsPopupWindow`）与 `MacAlertDialog` / `MacSheet` 模态遮罩自然拦截底层交互，并在关闭 Popup 后自动恢复打开前的键盘焦点。
   - `PointerRouter` 统一管理指针悬停（`PointerEntered` / `PointerExited`）、按下捕获与丢失恢复（`OnPointerCaptureLost`）、应用内拖拽（`MacDragDropManager`）以及光标形态（`MacCursorType`）向上传播至 `IPlatformWindow.SetCursor`。
   - `FocusManager` 维护可聚焦控件集合、键盘事件隧道与冒泡路由（`OnPreviewKeyDown` → `OnKeyDown`）及 `Tab` / `Shift+Tab` 焦点循环，配合 `MacScrollViewer.ScrollIntoView` 自动滚入可视区，并在焦点或文本光标变更时通过 `MacWindowRoot.SyncImeCaretRect()` 实时同步系统 IME 输入法候选窗位置。
5. **事件驱动按需唤醒（`RenderOnDemand`）、脏区局部重绘与子树裁剪**：
   - `MacPlatformOptions.RenderOnDemand` 默认启用（`true`）。除了 `MacWindowRoot.HasPendingRender` 外，元素树还通过零分配的 **`MacElement.GetNextAnimationWakeDelaySeconds()`** 向平台宿主精确汇报下次唤醒延迟：`0.0` 表示连续满帧动画（如页面过渡、弹簧拖动、平滑滚动），正秒数表示低频事件唤醒（如 `530 ms` 光标闪烁、`12 Hz` 旋转加载环或 Toast 倒计时），`null` 表示完全静止。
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
| 中央包版本管理 | `Directory.Packages.props` | 全局锁定 `SkiaSharp 3.119.4`、`HarfBuzzSharp.NativeAssets.* 8.3.1.5`、`Avalonia.Angle.Windows.Natives` 与 `xunit.v3.mtp-v1 3.2.2`，避免多项目版本漂移 |

### `.NET 4.8` 编码红线（贡献者须知）

在编写或修改任何框架代码时，需始终遵守以下跨 TFM 规范：

- 使用 `MathHelper.Clamp` / `MathHelper.Cbrt` / `MathHelper.Lerp`，禁止裸调 `Math.Clamp` / `Math.Cbrt`。
- 字符串不区分大小写包含判断使用 `str.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0`，禁止使用 `string.Contains(string, StringComparison)`。
- 字符串切片使用 `Substring(...)`，禁止在 `net48` 代码路径中使用 `str[..n]` 范围索引语法。
- 禁止在未加 `#if NET5_0_OR_GREATER`（或 `#if NET8_0_OR_GREATER`）保护时调用 `HashCode.Combine`、`Dictionary.GetValueOrDefault` 或 `Collection.TryAdd`。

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
│   │   ├── Abstractions/          # IMacCanvas, IMacVectorCanvas, IMacCanvasSnapshotProvider, IMacTextMeasurer, IMacTextShaper, IMacAnimatedImageDecoder, IMacStreamingAnimatedImageDecoder, IMacTrayIcon, WindowTransitions, RenderBackend
│   │   ├── Animation/             # SpringParameters, MacSprings, SpringAnimation, EasingCurves, AnimationClock
│   │   ├── Binding/               # MacObservableProperty<T>, MacObservableList<T>, MacRelayCommand, MacValidator<T>
│   │   ├── Compatibility/         # CompilerPolyfills, MathPolyfills (MathHelper)
│   │   ├── Controls/              # 125 个苹果风格原生控件（Buttons/Charts/DataGrid/Display/Feedback/Input/Menus/Navigation/Pickers/Selectors/Showcase/Workspace）
│   │   ├── Core/                  # MacElement 脏标志可视化树、MacTextMetrics 与链式构建扩展
│   │   ├── Data/                  # MacVirtualizingViewport, MacSelectionModel
│   │   ├── Design/                # OklchColor, OklchColorMath, MacDynamicColor
│   │   ├── Facades/               # MacAppBuilder, MacConfig (DPI/Subpixel/LiquidGlassRefraction), MacDispatcher, MacEventHub, MacFeedback, MacFileDialog, MacWindowManager
│   │   ├── Graphics/              # DrawRecord, RecordingCanvas (IMacCanvas + IMacVectorCanvas 无头断言画布)
│   │   ├── Input/                 # FocusManager, PointerRouter
│   │   ├── Layout/                # MacStackPanel, MacGrid, MacDockPanel, MacWrapPanel, MacUniformGrid, MacViewbox, MacResizablePane, MacSplitView, MacScrollViewer
│   │   ├── Localization/          # MacLocalization 多语言引擎 (zh-CN / en-US / 自定义字典)
│   │   ├── Overlay/               # MacPopupLayer, PopupPositioner
│   │   ├── Platform/              # PlatformInfo 运行时 OS 检测
│   │   ├── Primitives/            # 几何/画刷/描边/混合模式/2D矩阵原语、MacImageSource、MacExportPrimitives (MacImageExportFormat / MacPdfPage / MacPdfMetadata)
│   │   ├── Text/                  # MacUnicodeBiDi (UAX #9), MacGraphemeCluster (UAX #29), MacFontRegistry, MacFormattedText, MacTextSelection, MacUndoRedoStack<T>
│   │   └── Theme/                 # MacTheme, MacSystemColors, MacTypography, ControlSizeMetrics
│   ├── MacUI.Sharp.Desktop/       # 一键桌面聚合包（Metapackage：聚合 Core + Skia + Win32 + Linux）
│   ├── MacUI.Sharp.Skia/          # SkiaMacCanvas, SkiaHarfBuzzTextShaper, SkiaTextMeasurer, SkiaTypefaceCache, SkiaResourceCaches (Squircle/9-Slice 阴影/渐变着色器/模糊/字体/微噪点), SkiaImageCache, SkiaAnimatedImageDecoder, SkiaLiquidGlassShader, SkiaSurfaceHost, MacGenieEffectRenderer, SkiaSnapshotExporter
│   ├── MacUI.Sharp.Win32/         # Win32 宿主、Imm32 IME、OLE 拖拽、Win32TrayIcon、IOsPopupWindow、Win32GenieAnimator、ClearType 亚像素探测与 ANGLE/WGL/Vulkan/DIBSection 呈现器
│   └── MacUI.Sharp.Linux/         # Linux X11 & 原生 Wayland 宿主、XDG Portal、Xdnd、XIM IME、LinuxTrayIcon、X11GenieAnimator、Xft.rgba 亚像素探测与呈现器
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
