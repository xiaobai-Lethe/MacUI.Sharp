# 更新日志 / Changelog

本文档记录 **MacUI.Sharp** 每个公开版本的主要变化。

---

## [V1.0-BETA] (1.0.0-beta.1) - 2026-12-15

**MacUI.Sharp** 首个 **1.0 公测里程碑版本**（对应 NuGet 包版本 `1.0.0-beta.1` / First 1.0 Public Beta Milestone）：跨越 **20 个连续候选版本**（`V0.5-RC1` → `V0.9-RC4` → `V1.0-BETA`，历经 0.5 / 0.6 / 0.7 / 0.8 / 0.9 五大工程演进系列）的全面沉淀与端到端实机验证，面向 **Windows（Win32）** 与 **Linux（X11 / 原生 Wayland）** 双桌面平台及全部 **5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）** 正式进入 1.0 公测阶段。本里程碑整合了完整的核心 UI 引擎、高性能 Skia 渲染API 与国际化文本排版引擎、生产级 Win32 / X11 / 原生 Wayland 平台后端与零告警 NativeAOT 发布能力、125+ 企业级控件与 100% 语义化无障碍体系，以及涵盖全部 7 个官方 NuGet 包、无头测试框架、内置 `F12` 开发者工具、实战参考应用 `samples/MacNotes`、中英文双语 VitePress 文档站与 500 轮零泄漏浸泡验证的完整工程交付闭环。

> **English Summary**: **MacUI.Sharp `V1.0-BETA` (`1.0.0-beta.1`)** is our first 1.0 public beta milestone, culminating **20 milestone releases** (`V0.5-RC1` → `V0.9-RC4` → `V1.0-BETA`) across five major engineering series for **Windows (Win32)** and **Linux (X11 / Native Wayland)** on all **5 target frameworks (`net48;net8.0;net9.0;net10.0;net11.0`)**. It unites the complete core UI engine, high-performance Skia rendering API and international typography engine, production Win32 / X11 / Native Wayland backends with zero-warning NativeAOT (`PublishAot=true`), 125+ enterprise controls with 100% semantic accessibility, all 7 official NuGet packages with package validation, headless UI testing, built-in `F12` DevTools, the `samples/MacNotes` reference app, a full EN/ZH VitePress Wiki, and a 500-cycle zero-leak soak gate.

### Series 0.5 & 核心 UI 引擎（Core UI Engine & Series 0.5 Foundation）
- **一键聚合包与核心视觉树架构（`MacUI.Sharp.Desktop`, Routed Events & `Opacity` `SaveLayer` Compositing）**：
  - 推出一键安装聚合包 `MacUI.Sharp.Desktop` 与 `MacDesktopApp.Create()` 统一启动入口；确立全视觉树生命周期（`AttachedToVisualTree` / `DetachedFromVisualTree`）、26 个容器统一的 2D `RenderTransform` 与 `HitTestCore`、零重排画布平移 `MacScrollViewer`、`MacDragDropManager` / `IRichClipboard` 与顶层反馈浮层；
  - 构建统一路由事件系统 `MacRoutedEvent<TArgs>`（`Tunnel` / `Bubble` / `Direct`）及 `MacElement` 组合 `Opacity` 的 `SaveLayer` 离屏合成，消除半透明子树透叠伪影；
  - Unified `MacUI.Sharp.Desktop` onboarding, visual tree lifecycle, 26-container `RenderTransform`/`HitTestCore`, zero-arrange `MacScrollViewer`, `MacRoutedEvent<TArgs>` (`Tunnel`/`Bubble`/`Direct`), and group `Opacity` `SaveLayer` compositing.
- **布局、输入和弦、撤销事务与富文本（`MacCanvas`, `MacGridSplitter`, Chords, `MacUndoHistory` & `MacRichTextBlock`）**：
  - 补齐 `MacCanvas`（绝对定位与 Z-index）、`MacGridSplitter`（指针拖拽与键盘微调）及可观察 `MacGrid` 轨道；
  - 落地 `MacKeyBinding` / `MacMouseBinding` / `MacKeyChord` / `MacChordGestureRouter` 和弦输入路由、命令式事务撤销重做 `MacUndoHistory`、多片段内联富文本 `MacRichTextBlock` / `MacFormattedText`（选区、复制与可点击超链接），以及完整 MVVM `ICommand` / `MacAsyncRelayCommand` / `INotifyDataErrorInfo` / `MacForm` 校验体系；
  - Delivered `MacCanvas`, `MacGridSplitter`, chorded input bindings (`MacKeyChord` / `MacChordGestureRouter`), atomic `MacUndoHistory`, multi-span `MacRichTextBlock`, and MVVM `ICommand` / `INotifyDataErrorInfo` / `MacForm` validation.
- **窗口管理、字体、OKLCH 主题、动画故事板与本地化 RTL（`MacWindowManager`, `MacFontRegistry`, OKLCH Themes, `AnimationClock` / `MacStoryboard` & `MacLocalization` + RTL）**：
  - 完善跨平台 `MacWindowManager`（强类型异步模态 `ShowDialogAsync<TResult>`、`MacShutdownMode`、`MacDispatcherTimer`、`FlashWindow`、任务栏角标与最大尺寸约束）与自定义/嵌入式字体加载中心 `MacFontRegistry`；
  - 推出基于感知均匀 OKLCH 色彩空间的品牌主题工厂（`MacTheme.CreateCustom` / `CreateFromHex`）与代码优先样式表 `MacStyle` / `MacStyleSheet`、`AnimationClock` 与声明式 `MacStoryboard` / `MacPropertyAnimation<T>` / 零反射 `MacInterpolators`（原生遵循 `ReduceMotion`），以及 NativeAOT 安全的 `MacLocalization`（JSON 词典、CLDR 复数规则、文化回退）与 RTL 双向布局支持；
  - Unified `MacWindowManager`, custom/embedded `MacFontRegistry`, OKLCH custom brand themes & code-first `MacStyleSheet`, `AnimationClock` & `MacStoryboard` (respecting `ReduceMotion`), and NativeAOT-safe `MacLocalization` with RTL support.

### Series 0.6 — 图形、矢量与国际化文本引擎（Graphics, Vector & Text Engine）
- **异步图像缓存、342 个矢量图标与进阶 SVG（`MacImageSource`, 342 SF-Style Icons, `MacSvgDocument` / `MacSvgIcon` & `MacDrawingSurface`）**：
  - 实现 `MacImageSource` 异步文件/流解码（`FromFileAsync` / `FromStreamAsync`）、EXIF 自动方向矫正、降采样解码、流式 O(1) 动图/APNG 与默认 192 MB 字节预算 LRU `SkiaImageCache`；
  - 内置 **342 个（340+）** 苹果 SF 风格无损矢量图标（`MacIconGlyph` / `MacIconCatalog`）及零分配复用缓存 `SKPath`，搭配全面升级的 SVG 渲染引擎（`MacSvgDocument` / `MacSvgIcon`，支持 `evenodd`、`<clipPath>`、虚线/渐变描边、仿射变换与混合模式）及 `MacDrawingSurface` / `IMacVectorCanvas` 自定义矢量渲染API；
  - Async/downsampled/EXIF-aware `MacImageSource` & 192 MB LRU `SkiaImageCache`, 342 (340+) SF-style vector icons with zero-alloc cached `SKPath`, upgraded `MacSvgDocument` / `MacSvgIcon`, and `MacDrawingSurface` / `IMacVectorCanvas`.
- **多格式导出、HarfBuzz 塑形与 BiDi 双向排版（`SkiaSnapshotExporter`, HarfBuzz Shaping & UAX #9 BiDi）**：
  - `SkiaSnapshotExporter` 全面支持 **PNG / WebP / JPEG** 栅格导出及无损**矢量 SVG** 与**多页矢量 PDF** 文档导出；
  - 深度集成 HarfBuzz 文本塑形（带 LRU 缓存、缓冲池与 OpenType 编程连字）、Unicode UAX #9 BiDi 双向文本排版与精准光标命中测试、原子化 ZWJ 彩色 Emoji 与字素簇导航、韩/日/中文字系统感知字体回退与真实显示器次像素排列检测；
  - Multi-format `SkiaSnapshotExporter` (PNG / WebP / JPEG / Vector SVG / Multi-Page PDF), pooled HarfBuzz shaping with OpenType ligatures, Unicode UAX #9 BiDi shaping & hit-testing, atomic ZWJ Emoji & grapheme navigation, and script-aware CJK font fallback.
- **全平台原生 IME 与持久 GPU 局部重绘（Full Win32/X11/Wayland IME & Retained GPU Dirty-Rect Partial Repaint）**：
  - 贯通 Windows Win32（`GCS_COMPATTR` / `GCS_COMPCLAUSE` / `IMR_QUERYCHARPOSITION` 分句下划线与候选窗精准定位）、Linux X11（安全固定参数 XIM + `XFilterEvent`）与 Linux 原生 Wayland（`zwp_text_input_v3`）的全平台完整 IME 输入法支持；
  - 落地持久 GPU 离屏层脏矩形局部重绘（Retained GPU Dirty-Rect Partial Repaint）、背景模糊脏区扩张防接缝、九宫格阴影与渐变着色器 LRU 缓存、可选 SkSL 光学液态玻璃折射着色器、动态 DPI 全缓存失效联动及大文档视口裁剪；
  - Full Win32 / X11 / Wayland IME composition, retained GPU dirty-rect partial repaint with backdrop blur inflation, 9-slice shadows, SkSL optical Liquid Glass refraction, dynamic DPI cache invalidation, and viewport culling.

### Series 0.7 — 桌面平台成熟度、NativeAOT 与脚手架（Platform Maturity, Templates, Benchmarks & NativeAOT）
- **Windows（Win32）生产级平台后端（Multi-Monitor Per-Monitor DPI v2, HiDPI & Self-Healing ANGLE D3D11 / WGL / Software）**：
  - 完整支持多显示器 Per-Monitor DPI v2（`GetDpiForMonitor`）与混搭缩放比 HiDPI 渲染、Windows 11 Snap Layouts（`HTMAXBUTTON`）、高精度触控板 sub-120 平滑滚轮、`NOTIFYICON_VERSION_4` 托盘与 Explorer 重启自恢复、Vista+ NativeAOT 安全 COM 文件框、富格式 OLE 拖放/剪贴板与高对比度/DWM 强调色检测；
  - 构建 **ANGLE Direct3D 11 + WGL OpenGL + 零拷贝 Software DIB** 自愈式图形渲染API，支持 `EGL_CONTEXT_LOST` / DXGI 重置 / `glGetGraphicsResetStatusARB` 自动恢复与软件 DIB 无感回退；
  - Production Win32 backend featuring Per-Monitor DPI v2 / HiDPI, Win11 Snap Layouts, precision touchpad scrolling, Vista+ NativeAOT-safe COM dialogs, rich OLE DnD/clipboard, and self-healing ANGLE D3D11 + WGL + zero-copy Software DIB rendering API.
- **Linux（X11 + 原生 Wayland）生产级平台后端（X11 Deep Integration & Native Wayland `wl_surface` / EGL / SHM / `zwp_text_input_v3`）**：
  - 原生 Wayland 实现完整生产级协议栈：`wl_surface` / `xdg_toplevel`、`wl_egl_window` 与 `wl_shm`、`wl_surface::frame` 合成器帧同步、`wl_output` v4 + `wp_fractional_scale_manager_v1` 分数倍 HiDPI 缩放、`wp_cursor_shape_manager_v1` 原生光标、`xdg_popup` 独立弹窗、`wl_data_device_manager` 剪贴板与拖放、`zwp_text_input_v3` 输入法、`zxdg_exporter_v2` Portal 句柄导出与安全 XKB 死键组合；
  - X11 实现现代 GLX 自愈恢复、双向 Xdnd v5 + `INCR` 大负载重组、完整 ICCCM 剪贴板（`PRIMARY` / `SAVE_TARGETS`）、XInput2 精确平滑滚动、非拉丁键盘 Group-0 快捷键、D-Bus SNI 托盘 + `dbusmenu`、非阻塞 XDG Portal 对话框与 XRandR 热插拔监听；
  - Production Linux backends delivering Native Wayland (`wl_surface` / EGL / SHM / compositor frame pacing / fractional HiDPI / `xdg_popup` / `zwp_text_input_v3`) alongside deep X11 integration (self-healing GLX, Xdnd v5 + `INCR`, XInput2, D-Bus SNI tray, non-blocking XDG Portal, XRandR hot-plug).
- **官方脚手架、基准套件与跨平台零告警 NativeAOT（`MacUI.Sharp.Templates`, `MacUI.Sharp.Benchmarks` & Zero-Warning `PublishAot=true`）**：
  - 发布官方项目模板包 `MacUI.Sharp.Templates`（`dotnet new macui-app` / `macui-mvvm`，内置 `EnableAot` 参数）与 BenchmarkDotNet 性能基准套件 `benchmarks/MacUI.Sharp.Benchmarks`（接入 `--smoke` CI 基准门禁及真实 `xvfb-run` X11 / 无头 `weston` 原生 Wayland 实机合成器窗口冒烟门禁）；
  - 在 `.NET 8`–`.NET 11` 全面达成 Windows 与 Linux 双平台 `PublishAot=true` / `PublishTrimmed=true` 零告警 NativeAOT 原生发布，并在 `net48` 精简约 **201.5 MB** 无效跨平台原生依赖；
  - Official `MacUI.Sharp.Templates`, `MacUI.Sharp.Benchmarks` (`--smoke` CI gate & live `xvfb-run` X11 / headless `weston` Wayland smoke gates), and zero-warning `PublishAot=true` NativeAOT across Windows & Linux.

### Series 0.8 — 企业级控件矩阵与全栈无障碍体系（Enterprise Controls & Full Accessibility）
- **企业级桌面控件全家桶（Enterprise Controls Suite）**：
  - 全面打磨并扩充 **`MacDataGrid`**（左右冻结列、`Star`/`Auto`/`Fill` 列宽、拖拽重排与列显隐、`Shift` 多列排序、按列过滤、TSV/CSV 复制与内联 IME 编辑）、**`MacTreeView` / `MacTreeDataGrid`**（多选、防循环拖拽重挂、`LoadChildrenAsync` 异步懒加载、`F2` 内联重命名与祖先保留过滤）、**`MacCodeEditor` / `MacTextArea` / `MacTextField`**（`MacSingleLineEditCore`、`Ctrl+F`/`Ctrl+H` 查找替换、`WordWrap`、真实 `\t` 制表位与大文档视口裁剪）；
  - 交付 **`MacCollectionView`**、可变行高 **`MacVirtualListView`**、企业级 **`MacChart`**（散点/气泡/水平柱/仪表盘/迷你走势图、双 Y 轴、缩放平移与 `NaN` 防护）、**`MacMarkdownView`**（GFM 删除线/任务列表、CJK 混排折行、文本选择复制与语法高亮代码块圆角裁剪）、**`MacWebView`**、**`MacTabStrip`**、**`MacDateTimePicker`**、**`MacDockWorkspace`**（拖拽停靠 + JSON 布局持久化）、**`MacPropertyGrid`**、溢出自适应 **`MacToolbar` / `MacSidebar` / `MacMenuBar`** 与全局 **`MacTooltipService`**；
  - Production-hardened `MacDataGrid`, `MacTreeView` / `MacTreeDataGrid`, `MacCodeEditor` / `MacTextArea`, `MacCollectionView`, variable-height `MacVirtualListView`, `MacChart`, `MacMarkdownView`, `MacWebView`, `MacTabStrip`, `MacDateTimePicker`, `MacDockWorkspace`, `MacPropertyGrid`, and global `MacTooltipService`.
- **125+ 控件 100% 语义化无障碍与跨平台辅助技术桥接（125+ Controls 100% Semantic Accessibility, Win32 UIA & Linux AT-SPI2）**：
  - 全部 **125+ 个控件** 100% 具备准确的非 `Custom` 语义化 `MacAccessibilityRole` 与非空 `GetAccessibilityName()`，并为 12 类复合/虚拟化集合控件完整暴露虚拟子无障碍节点；
  - **Windows Win32 UIA**：完整实现 **7 项深度控件模式**（`Selection`、`SelectionItem`、`ExpandCollapse`、`Scroll`、`Grid`、`GridItem`、`Text`）及基础交互模式，搭配 `UiaClientsAreListening()` 快速守卫的实时 `UiaRaise*` 事件广播与 TTL 快照缓存；
  - **Linux AT-SPI2**：通过动态加载 `libdbus-1.so.3` 实现真实 D-Bus 无障碍总线注册与实时 `org.a11y.atspi.Event.*` 信号发射，并在无头/无总线环境下自动安全离线回退；
  - 100% semantic non-`Custom` `MacAccessibilityRole` across all 125+ controls with virtual child nodes, Windows Win32 UIA 7 deep patterns + live `UiaRaise*` notifications & TTL caching, and Linux AT-SPI2 dynamic `libdbus-1.so.3` D-Bus bridge with safe offline fallback.

### Series 0.9 — 自动化测试、包治理、实战应用与零泄漏验收（Testing, Packaging, Real-World App & Soak Validation）
- **第 7 个官方 NuGet 包 `MacUI.Sharp.Headless` 与内置 `F12` 开发者工具（`MacUI.Sharp.Headless` & Built-in `F12` DevTools）**：
  - 推出 `MacUI.Sharp.Headless`（`UseHeadless()`、`MacHeadlessPlatformHost`、`MacTestSession` 键鼠/IME/剪贴板与虚拟时钟驱动、`MacVisualTreeQuery` 视觉树查询 DSL、`MacSnapshotAssert` 黄金 PNG / 像素差分 / 感知哈希断言）；
  - 上线内置 `F12` 开发者工具 `MacDevToolsOverlay`（`UseDevTools(MacKey.F12)`），集成实时 FPS/帧耗 HUD、布局边界可视化、脏矩形热力图、元素拾取器、视觉树、零反射 NativeAOT 安全属性检查器、事件日志与无障碍树预览；
  - Launched the 7th official NuGet package `MacUI.Sharp.Headless` (`MacTestSession`, `MacVisualTreeQuery`, `MacSnapshotAssert`) and built-in `F12` `MacDevToolsOverlay` inspector with zero-reflection NativeAOT-safe property inspection.
- **公共 API 稳定化、55+ 流式扩展与运行时元数据（Package Validation, 55+ Fluent Extensions & `MacFrameworkInfo`）**：
  - 全部 6 个核心类库包全面启用 `<EnablePackageValidation>true</EnablePackageValidation>` 二进制兼容闸门与 `[InternalsVisibleTo]`，底层原生 P/Invoke 与 polyfill 标注 `[EditorBrowsable(Never)]`，全部 7 个官方包通过 XML 文档注释审计并建立 6 程序集自动化公共 API 卫生测试；
  - 全面重构扩充 **`MacFluentExtensions`**（新增 **55+** 流式构建扩展覆盖 0.6–0.9 全系列控件与通用交互元数据），并新增零反射 **`MacFrameworkInfo`** 运行时元数据；
  - Enabled `<EnablePackageValidation>true</EnablePackageValidation>` across all 6 library packages, added `[EditorBrowsable(Never)]` P/Invoke hiding & 6-assembly API hygiene tests, delivered 55+ new fluent extensions in `MacFluentExtensions`, and introduced reflection-free `MacFrameworkInfo`.
- **实战参考应用、双语文档站与 500 轮零泄漏浸泡验收（`samples/MacNotes`, Full EN/ZH Wiki & 500-Cycle Soak Suite）**：
  - 交付三栏仿 Apple Notes 实战参考桌面应用 **`samples/MacNotes`**（MVVM、多窗口弹出、`MacUndoHistory`、语法高亮 `MacMarkdownView`、自定义 OKLCH 主题、零反射 JSON 自动保存、`F12` DevTools、5-TFM 无头 E2E 测试及 `PublishAot=true` 原生发布验证），并将官方 Demo `ProStudioPage` 模块化拆分为 4 个高内聚分部模块；
  - 建成完整的中英文（`zh-CN` / `en-US`）双语 VitePress 官方 Wiki（严格 `ignoreDeadLinks: false` 零死链校验）；
  - 完成核心容器、弹窗、图像缓存、快照导出、故事板、提示服务、窗口管理、开发者工具与无头运行时的全链路生命周期与零泄漏加固，通过 **500 轮**泄漏/压力/GC 不可达性持久浸泡测试验收；
  - Shipped the 3-pane Apple Notes reference app `samples/MacNotes` (verified across 5 TFMs and `PublishAot=true`), modularized Demo `ProStudioPage`, launched the full EN/ZH bilingual VitePress Wiki (`ignoreDeadLinks: false`), and passed the 500-cycle leak/stress/GC non-retention soak suite.

### 目标框架、支持平台与 7 个官方 NuGet 包（Targets, Platforms & 7 Official NuGet Packages）
- **严格 5 个目标框架（Strictly 5 TFMs）**：`net48`、`.NET 8`（`net8.0`）、`.NET 9`（`net9.0`）、`.NET 10`（`net10.0`）、`.NET 11`（`net11.0`），全框架保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable=true` / `IsAotCompatible=true` 零警告兼容；
- **桌面支持平台（Supported Desktop Platforms）**：Windows（Win32）与 Linux（X11 / 原生 Wayland）；
- **全部 7 个官方 NuGet 包统一版本 `1.0.0-beta.1`**：`MacUI.Sharp`、`MacUI.Sharp.Skia`、`MacUI.Sharp.Win32`、`MacUI.Sharp.Linux`、`MacUI.Sharp.Desktop`、`MacUI.Sharp.Headless`、`MacUI.Sharp.Templates`；同步更新根级 `Directory.Build.props`、`package.json`、VitePress 双语导航版本标识及官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用至 **`1.0.0-beta.1`**。

---

## [V0.9-RC4] (0.9.0-rc.4) - 2026-12-15

**MacUI.Sharp** V0.9 系列功能冻结与 `V1.0-BETA` 预演验收候选版（对应 NuGet 包版本 `0.9.0-rc.4` / Series 0.9 Freeze & V1.0-BETA Dry-Run）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）及 Skia 渲染API 完成 0.9 系列收官冻结与 V1.0-BETA 上线前全链路预演。重点打磨 `MacMarkdownView` 的 CJK 与任务列表换行排版及代码块裁剪视觉表现；对全栈核心容器、缓存、动画、浮层、窗口管理、开发者工具与无头测试运行时执行生命周期与零泄漏加固；新增 500 轮内存泄漏/压力/GC 不可达性持久浸泡测试套件与 `V1.0-BETA` 预演验收闸门；扩展 `MacUI.Sharp.Benchmarks` 性能基准并完成 `samples/MacNotes` 的 NativeAOT（`PublishAot=true`）发布验证；同步完成 CI 与 Release 发布工作流的 `V1.0-BETA`（`1.0.0-beta.1`）就绪审计与中英文双语文档站更新。

> **English Summary**: **MacUI.Sharp** `V0.9-RC4` (`0.9.0-rc.4`) completes the **Series 0.9 Freeze & V1.0-BETA Dry-Run** for Windows (Win32) and Linux (X11 / Native Wayland) with the Skia rendering API. This release polishes `MacMarkdownView` CJK/task-list wrapping and fenced code-block clipping, hardens lifecycle cleanup and zero-leak retention across core UI/Skia/headless subsystems, adds a 500-cycle leak/stress/GC non-retention soak suite and V1.0-BETA pre-flight acceptance gate, expands `MacUI.Sharp.Benchmarks` alongside NativeAOT (`PublishAot=true`) verification for `samples/MacNotes`, and completes the CI/Release workflow `V1.0-BETA` (`1.0.0-beta.1`) readiness audit and bilingual docs sync.

### `MacMarkdownView` 排版与视觉打磨（`MacMarkdownView` CJK, Task-List Wrapping & Code-Block Clipping Polish）
- **CJK 混排与任务列表自动换行精修（CJK & Task-List Line-Wrapping Polish）**：
  - 优化 `MacMarkdownView` 在中日韩（CJK）字符与西文混排场景下的按字素/词边界折行测量，以及 Markdown 任务列表（`- [ ]` / `- [x]`）复选框缩进后的悬挂折行对齐，确保在 `samples/MacNotes` 及窄视口文档预览中排版整洁无重叠、无截断；
  - Refined CJK/Latin mixed-script line wrapping and indented task-list (`- [ ]` / `- [x]`) hanging-wrap alignment for crisp readability across narrow and wide viewports.
- **围栏代码块区域裁剪与视觉收边（Fenced Code-Block Clipping Visual Polish）**：
  - 完善围栏代码块在 Skia 渲染API 绘制路径中的圆角容器裁剪与水平超长代码行边界收束，杜绝高亮文本或滚动内容溢出代码块背景边框；
  - Tightened Skia rounded-rect clipping for fenced code blocks so syntax-highlighted spans and long lines never bleed outside code-block container bounds.

### 全链路生命周期与零泄漏加固（Lifecycle & Zero-Leak Soak Hardening）
- **核心渲染、窗口、弹出层与资源缓存加固（Core Containers, Overlays, Caches & Services）**：
  - 对 `MacWindowRoot`、`MacPopupLayer`、`SkiaImageCache`、`SkiaSnapshotExporter`、`MacStoryboard`、`MacTooltipService`、`MacWindowManager`、`MacDevToolsOverlay` 与 `MacUI.Sharp.Headless` 执行系统性生命周期审计与零泄漏清理加固，确保窗口销毁、视觉树卸载、弹出层关闭、故事板停止、图像缓存淘汰与离屏快照导出后及时解除事件订阅、原生/Skia 句柄及强引用驻留；
  - Audited and hardened disposal, event unsubscription, cache eviction, and native/Skia handle release across `MacWindowRoot`, `MacPopupLayer`, `SkiaImageCache`, `SkiaSnapshotExporter`, `MacStoryboard`, `MacTooltipService`, `MacWindowManager`, `MacDevToolsOverlay`, and `MacUI.Sharp.Headless` to prevent lingering strong references or orphaned handles.

### 500 轮持久浸泡测试与 `V1.0-BETA` 预演验收闸门（500-Cycle Soak Suite & V1.0-BETA Pre-Flight Acceptance Gate）
- **500 轮泄漏、压力与 GC 不可达性持久浸泡测试（500-Cycle Leak / Stress / GC Non-Retention Soak Suite）**：
  - 新增高强度 500 轮反复创建、交互、布局、Skia 渲染API 离屏绘制、弹窗/提示/故事板驱动与销毁的持久浸泡测试套件，结合 `WeakReference` 与全代垃圾回收校验确认已卸载窗口、控件树与服务对象可被 GC 可靠回收（GC Non-Retention），内存占用保持平稳收敛；
  - Added a 500-cycle create/interact/render/dispose stress & leak soak suite using `WeakReference` + full GC checks to verify deterministic non-retention and bounded memory behavior.
- **`V1.0-BETA` 预演验收闸门（V1.0-BETA Pre-Flight Dry-Run Acceptance Gate）**：
  - 建立覆盖公开 API 稳定性、跨 5-TFM 兼容、无头 E2E 关键路径、无泄漏浸泡与打包产物的 `V1.0-BETA` 上线前预演验收闸门，为下一阶段 `1.0.0-beta.1` 正式开启奠定零回归基线；
  - Established the V1.0-BETA pre-flight dry-run acceptance gate spanning public API hygiene, 5-TFM parity, headless E2E flows, leak-free soak checks, and package validation.

### 性能基准扩展与 `MacNotes` NativeAOT 验证（Expanded `MacUI.Sharp.Benchmarks` & NativeAOT `MacNotes` Verification）
- **`MacUI.Sharp.Benchmarks` 基准覆盖扩展（Expanded Benchmark Suite）**：
  - 扩充 `MacUI.Sharp.Benchmarks` 覆盖更多高频布局、Markdown 排版、Skia 渲染API 绘制与控件交互热点路径，持续量化帧耗时与托管内存分配；
  - Expanded `MacUI.Sharp.Benchmarks` to cover additional hot paths across layout, Markdown rendering, Skia rendering API draws, and core control interactions.
- **`samples/MacNotes` NativeAOT 发布验证（NativeAOT `PublishAot=true` Verification）**：
  - 在 `.NET 8`–`.NET 11` 环境下完成实战参考应用 `samples/MacNotes` 的 `PublishAot=true` 原生 AOT 编译与发布验证，确保零反射 JSON 持久化、MVVM 绑定、OKLCH 主题、`MacMarkdownView` 与 `F12` 开发者工具在完整 NativeAOT 裁剪后零告警构建并稳定运行；
  - Verified `samples/MacNotes` under `PublishAot=true` on `.NET 8`–`.NET 11`, confirming zero trim/AOT warnings across reflection-free JSON persistence, MVVM, OKLCH themes, `MacMarkdownView`, and `F12` DevTools.

### CI/Release 就绪审计与双语文档站同步（CI & Release `V1.0-BETA` Readiness Audit & Bilingual Docs Sync）
- **CI 与 Release 工作流 `V1.0-BETA`（`1.0.0-beta.1`）就绪审计（CI & Release Workflow Audit）**：
  - 全面审查 GitHub Actions CI、多目标测试矩阵、符号包（`.snupkg`）与 7 个官方 NuGet 包发布工作流，确保面向 `V1.0-BETA`（`1.0.0-beta.1`）的版本标签解析、依赖校验、打包与发布流程就绪无阻塞；
  - Audited CI and Release workflows for `V1.0-BETA` (`1.0.0-beta.1`) readiness across the 5-TFM matrix, symbol packages (`.snupkg`), and all 7 official NuGet packages.
- **中英文双语文档站同步（Bilingual VitePress Docs Sync）**：
  - 同步更新中英文（`zh-CN` / `en-US`）VitePress 官方文档站版本标识与相关章节内容，并持续保持 `ignoreDeadLinks: false` 严格死链零错误通过；
  - Synchronized both `zh-CN` and `en-US` VitePress documentation locales and version navigation badges under strict `ignoreDeadLinks: false` verification.

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本、VitePress 双语导航版本标识与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.9.0-rc.4`。

---

## [V0.9-RC3] (0.9.0-rc.3) - 2026-12-15

**MacUI.Sharp** V0.9 系列实战参考桌面应用、Demo 深度模块化与全量双语文档站候选版（对应 NuGet 包版本 `0.9.0-rc.3` / Real-World Reference App, Modularized Demo & Full Bilingual Wiki）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）及 Skia 渲染API 交付首个完整实战参考桌面应用 `samples/MacNotes`（三栏仿 Apple Notes Markdown 笔记工作室，完整示范多窗口、MVVM、零反射持久化、自定义 OKLCH 主题与 5-TFM 无头 E2E 测试）；将官方 Demo 中 257 KB 的 `ProStudioPage` 清晰拆分为 4 个高内聚分部类模块；并将 VitePress 官方 Wiki 全面升级为完整的 `zh-CN` / `en-US` 双语文档站（补齐 `docs/en/` 全套英文文档并启用严格死链检查 `ignoreDeadLinks: false`）。

### 实战参考桌面应用：`samples/MacNotes`（Real-World Reference Desktop App: `samples/MacNotes`）
- **三栏仿 Apple Notes Markdown 笔记工作室（3-Pane Apple Notes-Style Markdown Notes Studio）**：
  - 新增 `samples/MacNotes` 端到端实战参考应用，基于 `MacDesktopApp` 与清晰分层的 MVVM 架构构建，采用文件夹/标签侧边栏、笔记列表与编辑器/预览三栏布局，完整演示现代桌面生产力应用的组织方式；
- **富编辑、实时预览与撤销重做（`MacUndoHistory` & Live Syntax-Highlighted `MacMarkdownView`）**：
  - 集成 `MacUndoHistory` 提供细粒度编辑撤销/重做历史管理，并搭配实时同步渲染与围栏代码块语法高亮的 `MacMarkdownView`，实现流畅的 Markdown 编写与预览联动体验；
- **自定义 OKLCH 主题与中英文双语切换（Custom OKLCH Themes & Bilingual ZH/EN）**：
  - 演示基于 OKLCH 色彩空间的自定义外观主题扩展，并内置实时中英文（ZH/EN）双语界面切换，完整展示外观系统与本地化基础设施的工程实践；
- **零反射 JSON 自动保存与多窗口弹出编辑（Reflection-Free JSON Auto-Save & Multi-Window Pop-Out）**：
  - 实现完全零反射的 JSON 自动保存持久化方案（原生兼容 `.NET 8`–`.NET 11` 裁剪与 NativeAOT 发布），并支持将单篇笔记以独立次级窗口弹出（Multi-Window Pop-Out）并行查看与编辑；
- **内置 `F12` 开发者工具与 5-TFM 无头端到端测试（`F12` DevTools & 5-TFM Headless E2E Tests）**：
  - 集成内置 `F12` 开发者工具调试体验，并配套覆盖全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）的 `MacUI.Sharp.Headless` 无头端到端（E2E）自动化测试，完整验证关键用户流与交互状态。

### 官方 Demo 深度模块化重构（Modularized Demo `ProStudioPage`）
- **257 KB 单文件拆分为 4 个高内聚分部类模块（257 KB → 4 Cohesive Partial Modules）**：
  - 将官方 Demo 中原先 257 KB 的超大单文件 `ProStudioPage` 清晰拆分为 4 个职责单一、高内聚的 `partial` 分部类模块，保持全部交互功能与视觉呈现完全一致，同时显著提升源码可读性、编译增量效率与后续维护体验。

### VitePress 全量双语文档站升级（Full Bilingual `zh-CN` / `en-US` VitePress Wiki）
- **完整 `docs/en/` 英文文档体系与双语 Locale 架构（Complete `docs/en/` English Documentation Suite）**：
  - 将 VitePress 官方文档站全面升级为完整的 `zh-CN` 与 `en-US` 双语多区域（Locales）架构，在 `docs/en/` 下系统补齐覆盖快速上手、架构与渲染API、控件库、外观主题、MVVM、多平台与测试指南的全套英文文档及导航侧边栏配置；
- **严格死链校验（Strict `ignoreDeadLinks: false`）**：
  - 在 VitePress 构建配置中启用严格的 `ignoreDeadLinks: false` 死链检查闸门，确保中英文文档站内全部站内链接、锚点与跨页跳转零失效。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.9.0-rc.3`。

---

## [V0.9-RC2] (0.9.0-rc.2) - 2026-12-15

**MacUI.Sharp** V0.9 系列 1.0 正式版前公共 API 清理、二进制兼容闸门与流式 API 全面焕新候选版（对应 NuGet 包版本 `0.9.0-rc.2` / Pre-1.0 Public API Cleanup, Binary Compatibility Gate & `MacFluentExtensions` Overhaul）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）及 Skia 渲染API 收敛 1.0 正式版前的全部公开 API 边界，在全部 6 个核心类库包启用 `<EnablePackageValidation>true</EnablePackageValidation>` 与 `[InternalsVisibleTo]`，将底层原始 P/Invoke 与 polyfill 辅助类型标注 `[EditorBrowsable(Never)]` 并完成全部 7 个官方包的 XML 文档注释审计；全面重构扩充 `MacFluentExtensions` 覆盖 0.6–0.9 全系列控件；新增零反射 `MacFrameworkInfo` 运行时元数据，面向全部 7 个官方包同步更新 `dotnet new` 模板与 `NUGET_README.md`，并新增覆盖 6 个核心程序集的自动化公共 API 卫生测试。

### 1.0 前公共 API 清理与二进制兼容闸门（Pre-1.0 Public API Cleanup & Binary Compatibility Gate）
- **包验证与友元程序集治理（`<EnablePackageValidation>true</EnablePackageValidation>` & `[InternalsVisibleTo]`）**：
  - 在全部 6 个核心类库包（`MacUI.Sharp`、`MacUI.Sharp.Skia`、`MacUI.Sharp.Win32`、`MacUI.Sharp.Linux`、`MacUI.Sharp.Desktop`、`MacUI.Sharp.Headless`）中启用 `<EnablePackageValidation>true</EnablePackageValidation>` 二进制兼容性校验闸门，持续验证跨 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）的程序集与包面一致性；
  - 为全部 6 个核心类库包统一配置 `[InternalsVisibleTo]`，收敛内部实现细节并允许测试与协同程序集安全访问，避免向外部用户暴露不必要的公有 API；
- **底层原生 P/Invoke 与多目标 Polyfill 隐藏（`[EditorBrowsable(Never)]` for Raw Win32/X11/Wayland P/Invoke & Polyfill Helpers）**：
  - 为 Windows（Win32）与 Linux（X11 / 原生 Wayland）底层原始 P/Invoke 辅助类以及 `.NET 4.8` / `.NET 8`–`.NET 11` 多目标 polyfill 辅助类型统一标注 `[EditorBrowsable(EditorBrowsableState.Never)]`，净化 IDE 智能提示列表，聚焦稳定的面向应用公共接口；
- **全部 7 个官方包 XML 文档注释审计（Complete XML Documentation Audit Across All 7 Packages）**：
  - 对全部 7 个官方 NuGet 包（上述 6 个核心类库包与 `MacUI.Sharp.Templates`）完成系统性 XML 文档注释审计与补全，确保公开类型、成员与 `<see cref="..."/>` 引用完整规范且保持零文档告警。

### `MacFluentExtensions` 全面重构与全控件覆盖（Complete `MacFluentExtensions` Overhaul for Series 0.6–0.9 Controls）
- **0.6–0.9 全系列控件流式扩展（Series 0.6–0.9 Controls Fluent Builders）**：
  - 全面重构与扩充 `MacFluentExtensions`，完整覆盖 `MacCanvas`、`MacGridSplitter`、`MacRichTextBlock`、`MacDrawingSurface`、`MacWebView`、`MacDateTimePicker`、`MacTabStrip`、`MacCollectionView`、`MacDataGrid`、`MacChart`、`MacTextField`、`MacCodeEditor` / `MacTextArea`、`MacForm` 与 `MacWindowRoot` 等 0.6–0.9 全系列控件，提供强类型、可链式组合且零反射的声明式 C# UI 编写体验；
- **通用元素交互与元数据流式辅助方法（Unified Element Fluent Helpers）**：
  - 统一补充与增强 `WithTooltip`、`WithClass`、`WithEventHandler` 与 `WithKeyChord` 通用扩展方法，支持以简洁流式语法配置工具提示、样式类、控件/路由事件处理器与键盘快捷键和弦。

### 运行时元数据、官方模板同步与公共 API 卫生测试（`MacFrameworkInfo`, Templates / `NUGET_README.md` & 6-Assembly Public API Hygiene Tests）
- **零反射运行时元数据（Reflection-Free `MacFrameworkInfo`）**：
  - 新增 `MacFrameworkInfo` 运行时元数据辅助类型，完全不依赖运行时反射即可读取框架版本、目标平台与运行时能力信息，原生兼容 `.NET 8`–`.NET 11` 裁剪与 NativeAOT 发布；
- **全部 7 个官方包 `dotnet new` 模板与 `NUGET_README.md` 同步（Updated `dotnet new` Templates & `NUGET_README.md`）**：
  - 面向全部 7 个官方 NuGet 包同步更新 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）与 `NUGET_README.md`，保持快速开始、包矩阵与版本依赖全面一致；
- **6 程序集自动化公共 API 卫生测试（Automated 6-Assembly Public API Hygiene Tests）**：
  - 新增覆盖全部 6 个核心类库程序集的自动化公共 API 卫生测试，持续校验公开 API 命名规范、`[EditorBrowsable(Never)]` 标注完整性与内部实现隔离边界。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.9.0-rc.2`。

---

## [V0.9-RC1] (0.9.0-rc.1) - 2026-12-15

**MacUI.Sharp** V0.9 系列无头自动化测试框架与内置 `F12` 开发者工具候选版（对应 NuGet 包版本 `0.9.0-rc.1` / Headless UI Testing & Built-in F12 DevTools）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）及 Skia 渲染API 推出全新第 7 个 NuGet 包 `MacUI.Sharp.Headless`，提供确定性无头 UI 自动化测试与离屏快照回归能力；同步上线内置 `F12` 开发者工具 `MacDevToolsOverlay`，集性能监控、可视化诊断、元素拾取、零反射属性检查、事件日志与无障碍树预览于一体，并在 `MacWindowRoot` 开放公共无头输入分发辅助接口，全面纳入 NativeAOT 冒烟验证。

### 全新第 7 个 NuGet 包：`MacUI.Sharp.Headless`（New 7th NuGet Package: `MacUI.Sharp.Headless`）
- **无头宿主与窗口运行时（`UseHeadless()`、`MacHeadlessPlatformHost` & `MacHeadlessWindow`）**：
  - 新增 `MacUI.Sharp.Headless` 官方 NuGet 包（全套第 7 个 NuGet 包），通过 `UseHeadless()` 引导接入 `MacHeadlessPlatformHost` 与 `MacHeadlessWindow`，无需真实显示器、Win32 窗口句柄或 X11/Wayland 合成器即可在本地与 CI 环境中完整运行布局、输入、焦点、无障碍与离屏渲染流程；
- **全功能测试会话（`MacTestSession`）**：
  - 提供统一的 `MacTestSession` 自动化测试驱动，支持指针（Pointer）、键盘（Keyboard）、IME 输入法组合、剪贴板（Clipboard）交互模拟以及确定性虚拟时钟（Virtual Clock）推进，精确驱动动画、悬停延迟与定时器而无需脆弱的线程休眠；
- **视觉树查询 DSL（`MacVisualTreeQuery` DSL）**：
  - 新增流式 `MacVisualTreeQuery` 视觉树查询 DSL，支持按控件类型、名称、文本、无障碍角色与层级关系快速检索、过滤并断言视觉树节点状态；
- **离屏快照断言（`MacSnapshotAssert`）**：
  - 基于离屏 Skia 渲染API 实现 `MacSnapshotAssert`，支持黄金 PNG（Golden PNG）截图生成与像素级差分（Pixel Diff）比对，并结合感知哈希（Perceptual Hash）容差校验，高效守护跨平台视觉回归。

### 内置 `F12` 开发者工具（Built-in `F12` DevTools: `MacDevToolsOverlay` & `UseDevTools(MacKey.F12)`）
- **零侵入式启用与快捷键切换（`MacDevToolsOverlay`、`UseDevTools(MacKey.F12)` & Demo `--devtools`）**：
  - 新增内置 `MacDevToolsOverlay` 调试覆盖层，通过 `UseDevTools(MacKey.F12)` 一行配置即可在任意应用中按 `F12` 热键随时呼出或隐藏，并在官方 Demo 中新增 `--devtools` 命令行参数支持启动即启用；
- **性能与绘制诊断叠加层（Live FPS / Frame-Time Performance HUD, Layout Bounds Visualizer & Dirty-Rect Heatmap）**：
  - 内置实时 FPS 与帧耗时性能 HUD（Performance HUD），直观监测布局与 Skia 渲染API 帧表现；
  - 提供布局边界可视化器（Layout Bounds Visualizer）与脏矩形热力图（Dirty-Rect Heatmap），一目了然地定位过度重排与高频重绘区域；
- **交互式元素拾取、视觉树与零反射属性检查器（Interactive Element Picker, Visual Tree & Zero-Reflection Property Inspector）**：
  - 支持交互式元素拾取器（Element Picker）直接在画布上悬停/点击定位控件，联动浏览完整视觉树（Visual Tree）；
  - 内置零反射属性检查器（Zero-Reflection Property Inspector），全程不依赖运行时反射，完全兼容 `.NET 8`–`.NET 11` NativeAOT 与裁剪构建；
- **事件日志与无障碍树预览（Event Log & Accessibility Tree Preview）**：
  - 内置实时事件日志（Event Log）面板追踪输入与交互路由，并提供无障碍树预览（Accessibility Tree Preview）直观审查 `MacAccessibilityRole`、无障碍名称与虚拟子节点结构。

### 公共无头输入分发接口与 NativeAOT 冒烟覆盖（Public `MacWindowRoot` Headless Input Dispatch & NativeAOT Smoke Coverage）
- **`MacWindowRoot` 公共无头输入分发辅助接口（Public Headless Input Dispatch Helpers）**：
  - 在 `MacWindowRoot` 上开放规范化的公共无头输入分发辅助方法，统一衔接指针、键盘、IME 与窗口级输入路由，为 `MacUI.Sharp.Headless` 及第三方测试工具提供稳定的一等集成能力；
- **NativeAOT 冒烟测试扩展（NativeAOT Smoke Coverage）**：
  - 在 `MacUI.Sharp.AotSmoke` 中新增针对 `MacUI.Sharp.Headless` 与 `MacDevToolsOverlay` 的覆盖路径，确保持续在 `.NET 8`–`.NET 11` `PublishAot=true` 与 `IsTrimmable=true` 模式下保持零裁剪与零 AOT 警告。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.9.0-rc.1`。

---

## [V0.8-RC4] (0.8.0-rc.4) - 2026-12-15

**MacUI.Sharp** V0.8 系列完整无障碍支持与功能冻结候选版（对应 NuGet 包版本 `0.8.0-rc.4` / Full Accessibility & Series 0.8 Freeze）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）及 Skia 渲染API 完成 V0.8 系列功能冻结与全栈无障碍闭环，实现全部 125+ 个控件的 100% 语义化 `MacAccessibilityRole` 与非空 `GetAccessibilityName()` 覆盖，为 12 类核心复合/虚拟化集合控件补齐虚拟子无障碍节点，全面落地 Windows Win32 UIA 深度模式、带 `UiaClientsAreListening()` 快速守卫的实时 `UiaRaise*` 事件广播与 TTL 快照缓存，以及 Linux AT-SPI2 基于动态 `libdbus-1.so.3` 的真实 D-Bus 注册、实时 `org.a11y.atspi.Event.*` 信号发射与安全离线回退，并完成 NativeAOT 冒烟扩展、官方 Demo 展示更新及 VitePress 文档站与 README 全量同步。

### 全控件语义化无障碍与虚拟子节点（100% Control Accessibility & Virtual Child Nodes）
- **全部 125+ 控件语义角色与名称全覆盖（`MacAccessibilityRole` & `GetAccessibilityName()`）**：
  - 完成全部 125+ 个控件的无障碍语义收敛，确保每个控件均提供准确的语义化 `MacAccessibilityRole` 与非空、可被屏幕阅读器识别的 `GetAccessibilityName()` 描述；
- **12 类复合与虚拟化控件虚拟子无障碍节点（Virtual Child Accessibility Nodes）**：
  - 为 `MacDataGrid`、`MacTreeView`、`MacTreeDataGrid`、`MacListView`、`MacVirtualListView`、`MacCollectionView`、`MacTabView`、`MacTabStrip`、`MacMenuBar`、`MacContextMenu`、`MacSegmentedControl` 与 `MacSidebar` 补齐细粒度虚拟子无障碍节点暴露，使表格行列单元格、树节点、虚拟化列表/网格项、标签页、菜单项、分段项与侧边栏导航项均可通过辅助技术直接定位、朗读与交互。

### Windows Win32 UIA 深度模式、实时事件与缓存（Win32 UIA Deep Patterns, Live `UiaRaise*` Events & TTL Snapshot Caching）
- **全套 UIA 深度交互模式（Deep UIA Patterns）**：
  - 在 Windows（Win32）UI Automation 后端全面实现 `Selection`、`SelectionItem`、`ExpandCollapse`、`Scroll`、`Grid`、`GridItem` 与 `Text` 深度控件模式，精准支持集合选择、树节点展开折叠、滚动视口查询、数据表格行列寻址及文本选区/内容读取；
- **实时 `UiaRaise*` 事件广播与 `UiaClientsAreListening()` 快速守卫**：
  - 接入实时 `UiaRaise*` 焦点、属性变更、结构变更与模式事件通知，并前置 `UiaClientsAreListening()` 快速守卫，在未挂载屏幕阅读器或辅助技术客户端时保持零额外事件构建开销；
- **TTL 快照缓存（TTL Snapshot Caching）**：
  - 引入基于生存时间（TTL）的无障碍树与节点快照缓存策略，显著降低高频 UIA 客户端轮询与遍历对主 UI 线程及 Skia 渲染API 帧率的影响。

### Linux AT-SPI2 真实 D-Bus 注册与实时信号（Linux AT-SPI2 Real D-Bus Registration & Live Signal Emitters）
- **动态 `libdbus-1.so.3` 真实 D-Bus 注册**：
  - 升级 Linux AT-SPI2 后端，通过动态加载 `libdbus-1.so.3` 实现与系统无障碍总线的真实 D-Bus 应用注册与对象树导出，同时保持零硬链接依赖与 NativeAOT 友好；
- **实时 `org.a11y.atspi.Event.*` 信号发射与安全离线回退（Safe Offline Fallback）**：
  - 新增实时 `org.a11y.atspi.Event.*` 信号发射器，向 Orca 等 Linux 屏幕阅读器及时推送焦点、状态、属性与选区变更通知；在无头 CI 或缺少 AT-SPI2/D-Bus 会话的环境自动进入安全离线回退模式，确保窗口与交互稳定无异常。

### V0.8 系列冻结、NativeAOT 覆盖、Demo 与文档同步（Series 0.8 Freeze, NativeAOT Smoke, Demo & Docs Sync）
- **NativeAOT 冒烟测试扩展（NativeAOT Smoke Expansion）**：
  - 扩充 `MacUI.Sharp.AotSmoke` 对 V0.8 全系列核心引擎、新控件、无障碍提供程序及 Skia 渲染API 路径的覆盖，持续守护 `.NET 8`–`.NET 11` `PublishAot=true` 与裁剪模式零警告通过；
- **官方 Demo 展示更新与文档站全量同步（Demo Showcases & Synced VitePress Docs / READMEs）**：
  - 更新官方 Demo 展示页面以全面呈现 V0.8 系列功能与完整无障碍交互体验；
  - 全量同步中英文 VitePress 文档站与仓库 / NuGet `README`，覆盖 V0.8 系列完整控件清单、引擎架构、跨平台无障碍能力（Windows Win32 UIA & Linux AT-SPI2）与构建指南。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.8.0-rc.4`。

---

## [V0.8-RC3] (0.8.0-rc.3) - 2026-12-15

**MacUI.Sharp** V0.8 系列新控件、企业级图表/工作区与全控件一致性候选版（对应 NuGet 包版本 `0.8.0-rc.3` / Series 0.8 New Controls, Enterprise Charts/Workspace & Cross-Control Uniformity）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）及 Skia 渲染API 全面扩充桌面控件生态与交互一致性，新增全局工具提示服务 `MacTooltipService`、全新核心控件（`MacWebView`、`MacDateTimePicker`、`MacTabStrip`、`MacCollectionView`）与可变行高 `MacVirtualListView`，全面升级 `MacChart`、`MacToolbar`、`MacSidebar`、`MacMenuBar`、`MacDockWorkspace`、`MacPropertyGrid` 与 `MacMarkdownView` 企业级能力，并完成跨控件一致性专项治理。

### 全局工具提示服务（`MacTooltipService` & Unified Tooltip Support）
- **统一工具提示调度与呈现（`MacTooltipService`）**：
  - 引入全局工具提示服务 `MacTooltipService`，提供一致的悬停延迟、自动定位避让、主题外观适配与生命周期回收机制；
- **全树及关键控件统一接入**：
  - 在基类 `MacElement.Tooltip` 上提供声明式工具提示属性，并在 `MacIconButton.TooltipText` 与 `MacStatusBarItem.Tooltip` 上无缝接入 `MacTooltipService`，确保图标按钮、状态栏项与常规控件具备一致的提示交互体验。

### 全新控件与可变行高虚拟化（New Controls & Variable-Height `MacVirtualListView`）
- **嵌入式网页视图（`MacWebView`）**：
  - 新增 `MacWebView` 控件，支持在桌面应用中嵌入与托管网页内容及导航交互；
- **日期时间选择器（`MacDateTimePicker`）**：
  - 新增 `MacDateTimePicker` 复合控件，统一整合日期与时间选择编辑体验，适配表单与数据筛选场景；
- **独立标签页条（`MacTabStrip`）**：
  - 新增轻量级独立标签条控件 `MacTabStrip`，支持标签切换、重排/关闭扩展及灵活搭配自定义内容容器；
- **虚拟化网格/集合视图与可变行高列表（`MacCollectionView` & Variable-Height `MacVirtualListView`）**：
  - 新增 `MacCollectionView` 集合视图控件，满足卡片流、网格与多列数据项展示需求；
  - 升级 `MacVirtualListView`，新增可变行高（Variable-Height）虚拟化测量与滚动定位支持，高效承载高度各异的大规模列表项。

### 企业级图表与桌面工作区控件升级（Enterprise `MacChart`, Navigation Chrome, `MacDockWorkspace`, `MacPropertyGrid` & `MacMarkdownView`）
- **企业级图表（Enterprise `MacChart`）**：
  - 新增散点图（`Scatter`）、气泡图（`Bubble`）、水平柱状图（`HorizontalBar`）、仪表盘（`Gauge`）与迷你走势图（`Sparkline`）图表类型；
  - 支持双 Y 轴（Dual-Y）多量纲数据叠加展示，新增交互式缩放与平移（Zoom/Pan）数据探索能力，并在数据解析、坐标映射与 Skia 渲染API 绘制路径中全面加强 `NaN` 数值安全防护（NaN Safety）；
- **导航与窗口外观控件增强（`MacToolbar`, `MacSidebar` & `MacMenuBar`）**：
  - 为 `MacToolbar` 新增空间不足时的溢出（Overflow）折叠与弹出访问机制；
  - 为 `MacSidebar` 新增垂直滚动（Vertical Scroll）支持，确保多分组长侧边栏在小尺寸窗口下完整可访问；
  - 为 `MacMenuBar` 新增窄宽度溢出（Overflow）处理与桌面标准的 `Alt` 键菜单快捷访问（Alt-Key Access）；
- **停靠工作区持久化（`MacDockWorkspace`）**：
  - 为 `MacDockWorkspace` 新增面板拖拽停靠（Drag-Dock）交互与 JSON 布局序列化/反序列化持久化（JSON Layout Persistence），支持保存与恢复复杂多面板 IDE/工具布局；
- **属性网格增强（`MacPropertyGrid`）**：
  - 为 `MacPropertyGrid` 新增 POCO 对象与元数据（Metadata）自动绑定能力，并升级枚举与颜色属性编辑器为真实的 Enum / Color 弹出选择器（Real Enum/Color Popups）；
- **Markdown 视图增强（`MacMarkdownView`）**：
  - 为 `MacMarkdownView` 新增正文文本选择与复制（Text Selection / Copy）交互，并为围栏代码块新增语法高亮（Syntax-Highlighted Code Blocks）渲染支持。

### 全控件一致性专项治理（Cross-Control Uniformity Sweep）
- **视觉树卸载弹窗清理与指针捕获恢复（`OnDetachedFromVisualTree` & `OnPointerCaptureLost`）**：
  - 统一排查并加固带弹出层的控件，在 `OnDetachedFromVisualTree` 时自动关闭并清理挂起的弹出窗口与服务句柄，杜绝孤儿弹窗与资源泄漏；
  - 跨交互控件统一实现 `OnPointerCaptureLost` 处理，确保外部焦点切换或合成器取消捕获时可靠复位按压与拖拽状态；
- **命令、校验、输入法与双向绑定统一覆盖（`ICommand`, `IMacValidatable`, IME & Two-Way `MacBindableExtensions`）**：
  - 统一扩展 `ICommand` 命令绑定与 `CanExecute` 联动覆盖面，以及 `IMacValidatable` 输入校验契约在表单与可编辑控件中的一致接入；
  - 全面补齐输入控件的 IME 输入法组合支持，并完善双向数据绑定流式扩展 `MacBindableExtensions`，提供一致的 MVVM 开发体验。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.8.0-rc.3`。

---

## [V0.8-RC2] (0.8.0-rc.2) - 2026-12-15

**MacUI.Sharp** V0.8 系列企业级数据表格、树形视图与代码/文本编辑器候选版（对应 NuGet 包版本 `0.8.0-rc.2` / Series 0.8 Enterprise DataGrid, TreeView & Code/Text Editors）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）及 Skia 渲染API 全面升级核心数据展示与文本编辑体验，围绕 `MacDataGrid`、`MacTreeView` / `MacTreeDataGrid`、`MacCodeEditor` / `MacTextArea`、`MacTextField`、全新共享单行编辑内核 `MacSingleLineEditCore` 及 `MacForm` 落地完整的企业级桌面交互能力。

### 企业级数据表格（Enterprise `MacDataGrid`）
- **左右冻结列与弹性列宽（Frozen Left/Right Columns & `Star`/`Auto`/`Fill` Column Widths）**：
  - 支持左侧与右侧列冻结（Frozen Left/Right Columns），在水平滚动海量列数据时保持关键标识列与操作列固定可见；
  - 原生支持 `Star`（权重比例分配）、`Auto`（内容自适应）与 `Fill`（剩余视口填充）列宽模式，并配备可拖拽水平滚动条（Draggable Horizontal Scrollbar）以流畅浏览宽表格；
- **列重排、可见性管理、多列排序与按列过滤（Column Reorder, Visibility Picker, Shift Multi-Column Sort & Per-Column Filters）**：
  - 支持表头拖拽重排（Drag-Reorder）与列可见性选择器（Visibility Picker），满足用户按需定制表格列结构；
  - 支持按住 `Shift` 键执行多列联合排序（Shift Multi-Column Sort），并提供按列独立过滤（Per-Column Filters）；
  - 跨排序与过滤操作按数据项标识（Item-Identity-Preserving Selection）自动保留当前选中状态，避免行序变动导致选区漂移；
- **复选框列、`Ctrl+C` 导出、行上下文菜单与内联编辑（Checkbox Columns, TSV/CSV Copy, Row Context Menu & Inline `BeginEdit`）**：
  - 原生支持复选框列（Checkbox Columns）与行级上下文菜单（Row Context Menu），开箱覆盖批量勾选与行快捷操作场景；
  - 支持 `Ctrl+C` 将选中内容复制为 TSV/CSV 格式文本，便于无缝粘贴至电子表格或数据分析工具；
  - 在 `BeginEdit` 内联单元格编辑中完整接入原生 IME 输入法组合与自动水平滚动（H-Scroll），确保长文本与多语种单元格编辑自然顺畅。

### 树形视图与树形数据表格（`MacTreeView` & `MacTreeDataGrid`）
- **多选与防循环拖拽重排/重挂（Multi-Select & Drag-Reorder / Reparent with Cycle Prevention）**：
  - 为 `MacTreeView` 与 `MacTreeDataGrid` 新增多选（Multi-Select）能力，并支持节点拖拽重排与跨层级重挂父节点（Drag-Reorder / Reparent），内置祖先循环引用检测防护（Cycle Prevention）以杜绝非法树拓扑；
- **异步懒加载、内联重命名与水平滚动（`LoadChildrenAsync`, `F2` Inline Rename & Horizontal Scroll）**：
  - 新增 `LoadChildrenAsync` 异步懒加载机制，支持按需异步展开大型远程或目录层级结构而不阻塞 UI 线程；
  - 支持按 `F2` 触发节点内联重命名（Inline Rename），并补齐宽层级节点的水平滚动（Horizontal Scroll）支持；
- **递归层级排序与祖先保留过滤（Recursive Hierarchical Sort & Ancestor-Preserving Filtering）**：
  - 支持对整棵树执行递归层级排序（Recursive Hierarchical Sort），并在过滤检索时自动保留命中节点的完整祖先链路（Ancestor-Preserving Filtering），清晰呈现层级归属。

### 代码编辑器与多行文本编辑器（`MacCodeEditor` & `MacTextArea`）
- **水平滚动与自动换行切换（Horizontal Scroll & `WordWrap` Toggle）**：
  - 为 `MacCodeEditor` 与 `MacTextArea` 引入水平滚动能力与动态 `WordWrap` 自动换行切换开关，兼顾超长代码行无折行阅读与长文档自动折行编辑；
- **查找与替换栏（`Ctrl+F` / `Ctrl+H` Find & Replace Bar）**：
  - 内置 `Ctrl+F` 查找与 `Ctrl+H` 查找替换交互栏，提供高亮定位、逐项替换与批量替换的完整代码与文本编辑工作流；
- **反缩进与真实 `\t` 制表位（`Shift+Tab` Unindent & True `\t` Tab Stops）**：
  - 支持单行与多行选区的 `Shift+Tab` 反缩进（Unindent），并在文本测量、光标命中与 Skia 渲染API 绘制路径中全面实现真实 `\t` 制表位（Tab Stops）列对齐。

### 单行编辑内核、`MacTextField` 与表单增强（`MacTextField`, `MacSingleLineEditCore` & `MacForm`）
- **增强型 `MacTextField`**：
  - 新增密码显隐眼睛按钮（Password Reveal Eye）与一键清空按钮（Clear Button），并完整支持丰富 IME 分句下划线（Rich IME Clause Underlines）以清晰呈现输入法组合态与分句焦点；
- **全新共享单行编辑内核（`MacSingleLineEditCore`）**：
  - 推出共享单行编辑内核 `MacSingleLineEditCore`，统一驱动 `MacAutoCompleteBox`、`MacEditableComboBox`、`MacTagInput` 与 `MacCommandPalette`，使各类复合输入控件共享一致的光标导航、选区编辑、剪贴板与 IME 交互体验；
- **`MacForm` 表单增强**：
  - 为 `MacForm` 新增水平标签布局（Horizontal Label Layout）、焦点内按 `Enter` 键提交表单（Enter Submission）以及一键重置表单状态的 `Reset()` 方法。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.8.0-rc.2`。

---

## [V0.8-RC1] (0.8.0-rc.1) - 2026-12-15

**MacUI.Sharp** V0.8 系列核心引擎 V1.0 架构完善候选版（对应 NuGet 包版本 `0.8.0-rc.1` / Series 0.8 Core Engine V1.0 Architecture Completion）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）及 Skia 渲染API 全面补齐核心 UI 引擎能力，带来统一路由事件系统 `MacRoutedEvent<TArgs>` 与 `MacElement` 组合 `Opacity` 的 `SaveLayer` 合成、声明式属性/关键帧动画与 `MacStoryboard` 编排引擎、自定义品牌 OKLCH 主题与代码优先样式表体系、全新 `MacCanvas` / `MacGridSplitter` 与可观察 `MacGrid` 轨道，以及输入绑定与和弦手势路由、命令式事务撤销重做、强类型异步模态对话框、应用关闭策略、调度器定时器与 NativeAOT 增强本地化体系。

### 统一路由事件与组合不透明度合成（Unified Routed Events & Group `Opacity` Compositing）
- **统一路由事件系统（`MacRoutedEvent<TArgs>`）**：
  - 引入强类型 `MacRoutedEvent<TArgs>`，完整支持 `Tunnel`（隧道预览）、`Bubble`（冒泡传播）与 `Direct`（直达目标）三种路由策略；
  - 在 `MacElement` 上提供统一的 `AddHandler`、`RemoveHandler` 与 `RaiseEvent` 接口，使复合控件与自定义元素能够一致地拦截、处理并冒泡交互事件；
- **组合 `Opacity` 离屏合成（Group `Opacity` `SaveLayer` Compositing）**：
  - 在 `MacElement` 的 Skia 渲染API 绘制路径中为非不透明子树接入 `SaveLayer` 离屏合成，消除半透明容器内子元素相互透叠的伪影，实现准确的整组不透明度混合效果。

### 声明式动画与故事板编排引擎（Declarative Animations & `MacStoryboard`）
- **声明式属性动画与关键帧（`MacPropertyAnimation<T>` & `MacKeyFrame<T>`）**：
  - 新增泛型声明式属性动画 `MacPropertyAnimation<T>` 与多段关键帧模型 `MacKeyFrame<T>`，支持丰富的缓动曲线与连续值过渡；
- **零反射插值器（`MacInterpolators`）**：
  - 提供完全无反射、NativeAOT 与裁剪安全的 `MacInterpolators` 强类型插值集合，覆盖数值、颜色、尺寸、矩形与变换等常用 UI 属性类型；
- **故事板编排与减弱动态效果（`MacStoryboard`）**：
  - 新增 `MacStoryboard` 时间轴编排引擎，支持 `Parallel`（并行）与 `Sequential`（顺序）组合调度，并原生遵循无障碍 `ReduceMotion` 设置自动收敛或瞬时完成动效。

### 自定义品牌 OKLCH 主题与代码优先样式系统（Custom Brand OKLCH Themes & Code-First Styling）
- **品牌级 OKLCH 主题派生（`MacTheme`）**：
  - 新增 `MacTheme.CreateCustom` 与 `MacTheme.CreateFromHex` 工厂方法，基于感知均匀的 OKLCH 色彩空间从任意品牌主色自动推导协调的深浅色语义色板；
  - 新增不可变链式定制方法 `WithFontFamily`、`WithFontScale` 与 `WithOverrides`，支持快速微调全局字体族、字号缩放比例及特定令牌覆盖；
- **代码优先样式与样式表（`MacStyle` / `MacStyleSheet` / `MacElement.Classes`）**：
  - 引入 `MacStyle`、`MacStyleSheet` 与 `MacElement.Classes` 类名集合，支持在 C# 中以类型安全、零反射的方式声明和复用控件样式规则、状态变体与作用域层叠。

### 布局增强：`MacCanvas`、`MacGridSplitter` 与可观察 `MacGrid` 轨道（Layout Primitives）
- **绝对定位容器（`MacCanvas`）**：
  - 新增 `MacCanvas` 自由定位画布容器，支持子元素绝对坐标定位与显式 `Z-index` 层级排序绘制和命中测试；
- **网格分割条（`MacGridSplitter`）**：
  - 新增 `MacGridSplitter` 交互式分隔控件，原生支持指针拖拽调整相邻行列尺寸以及焦点下的键盘方向键精确微调；
- **可观察 `MacGrid` 轨道（Observable `MacGrid` Tracks）**：
  - 将 `MacGrid` 行列轨道集合升级为可观察模式，动态增删或调整轨道定义时自动触发布局失效与重排。

### 输入手势、事务撤销、应用生命周期与增强本地化（Input, Undo, Lifecycle & Enhanced Localization）
- **快捷键、鼠标绑定与和弦手势（Input Bindings & Chords）**：
  - 新增 `MacKeyBinding`、`MacMouseBinding`、`MacKeyChord` 与 `MacChordGestureRouter`，支持多步组合键和弦路由与统一命令绑定；
  - 全面扩展 `MacKey`、`MacPointerButton` 与 `MacCursorType` 枚举覆盖范围，满足专业级桌面工具的键鼠交互与光标反馈需求；
- **命令式事务撤销重做（`MacUndoHistory`）**：
  - 引入命令式 `MacUndoHistory`，支持将多项变更合并为原子事务（Atomic Transactions）执行统一撤销与重做；
- **窗口对话框、关闭模式与调度定时器（Lifecycle Primitives）**：
  - 新增强类型异步模态对话框返回值接口 `ShowDialogAsync<TResult>`，简化带结果确认窗体的异步工作流；
  - 新增应用级关闭策略 `MacShutdownMode` 与 UI 线程安全的 `MacDispatcherTimer` 周期调度定时器；
- **增强型 `MacLocalization`**：
  - 全面升级 `MacLocalization`，支持 NativeAOT 安全的 JSON 语言词典加载、CLDR 复数规则（Plural Rules）格式化、规范区域文化回退链（Culture Fallback）以及开箱即用的框架内置本地化键。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.8.0-rc.1`。

---

## [V0.7-RC4] (0.7.0-rc.4) - 2026-12-15

**MacUI.Sharp** V0.7 系列冻结候选版（对应 NuGet 包版本 `0.7.0-rc.4` / Series 0.7 Freeze）：在 Windows（Win32）与 Linux（X11 / 原生 Wayland）双平台能力全面齐平的基础上完成 V0.7 系列功能冻结与全链路质量收敛，引入自动化 Linux 真实合成器（`xvfb-run` X11 与无头 `weston` 原生 Wayland）实机窗口冒烟门禁（`--live-smoke-ms`）及 BenchmarkDotNet `--smoke` 基准校验，新增统一跨平台 `MacWindowManager` 辅助方法与 `MacDesktopApp` V0.7 流式启动配置选项，扩展 `MacUI.Sharp.AotSmoke` 对 V0.7 系列能力与 Skia 渲染API 的 NativeAOT 校验覆盖，升级 Demo `WorkspacePage` 交互式平台控制面板，完成 VitePress 文档站与 README 全量同步，并确立 V0.7 系列 Windows↔Linux 平台能力对称性回归门禁。

### 自动化真实 Linux 合成器 CI 与发布门禁（Live Linux Compositor CI & Release Gates）
- **真实 X11 与无头原生 Wayland 窗口冒烟测试（`--live-smoke-ms`）**：
  - 在 CI 与 Release 工作流中落地自动化实机合成器验证门禁：同时运行基于 `xvfb-run` 的真实 X11 窗口生命周期与 Skia 渲染API 冒烟测试，以及基于无头 `weston` 合成器的原生 Wayland 真实窗口冒烟测试（`--live-smoke-ms`），确保窗口创建、消息泵调度、帧呈现与优雅退出在真实 Linux 图形会话中零故障通过；
- **BenchmarkDotNet `--smoke` CI 持续验证**：
  - 在 CI 流水线中接入 BenchmarkDotNet `--smoke` 轻量基准冒烟校验，持续守护核心渲染与布局热路径回归。

### 统一窗口管理辅助 API 与 `MacDesktopApp` V0.7 流式配置（Unified `MacWindowManager` Helpers & Fluent `MacDesktopApp` Options）
- **`MacWindowManager` 跨平台窗口辅助方法**：
  - 新增统一的高层窗口辅助方法 `FlashWindow`、`SetTaskbarOverlayIcon`、`SetMaxWindowSize` 与 `GetMaxWindowSize`，将 `IWindowAttentionCapability` 与 `IWindowSizeConstraintsCapability` 等底层平台能力以简洁一致的跨平台入口暴露给应用开发者，自动适配 Windows（Win32）与 Linux（X11 / 原生 Wayland）；
- **`MacDesktopApp` V0.7 流式启动选项**：
  - 扩展 `MacDesktopApp` 流式配置 API，提供 V0.7 系列窗口尺寸约束、任务栏提醒与桌面行为配置入口，开箱即用。

### NativeAOT 覆盖、Demo 交互控制与 Windows↔Linux 能力对称性回归（AotSmoke, Demo WorkspacePage & Capability Symmetry Gate）
- **扩展 `MacUI.Sharp.AotSmoke` V0.7 系列 NativeAOT 覆盖**：
  - 扩充 `MacUI.Sharp.AotSmoke` 冒烟工程，覆盖 V0.7 系列新增跨平台窗口管理辅助方法、流式配置选项、平台能力接口与 Skia 渲染API 路径，验证 `.NET 8`–`.NET 11` `PublishAot=true` 与裁剪模式零警告通过；
- **Demo `WorkspacePage` 交互式平台控制面板**：
  - 在官方 Demo 的 `WorkspacePage` 中新增交互式平台控制面板，支持实时体验窗口闪烁提醒（`FlashWindow`）、任务栏叠加角标（`SetTaskbarOverlayIcon`）及动态最大尺寸约束（`SetMaxWindowSize` / `GetMaxWindowSize`）等 V0.7 系列原生平台特性；
- **V0.7 系列 Windows↔Linux 平台能力对称性回归门禁**：
  - 建立自动化回归测试门禁，校验 Windows（Win32）与 Linux（X11 / 原生 Wayland）之间 V0.7 系列核心平台能力接口实现与跨平台契约的对称一致性，防止后续演进出现平台能力退化。

### 文档全量同步与构建规范（Documentation Sync & Verification）
- **VitePress 文档站与 README 全量同步**：
  - 同步更新 VitePress 中英文文档站及仓库/NuGet `README`，完整涵盖 V0.7 系列窗口管理辅助 API、`MacDesktopApp` 流式选项、Linux X11 / 原生 Wayland 与 Windows Win32 平台能力说明、Skia 渲染API 架构与自动化实机合成器验证流程；
- **多框架零警告与版本对齐**：
  - 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.7.0-rc.4`。

---

## [V0.7-RC3] (0.7.0-rc.3) - 2026-12-15

**MacUI.Sharp** V0.7 系列 Linux X11 深度交互、D-Bus SNI 托盘与非阻塞 Portal 候选版（对应 NuGet 包版本 `0.7.0-rc.3` / Series 0.7 Linux X11 Deep Interaction, D-Bus SNI Tray & Non-Blocking Portal）：围绕 Linux X11 桌面原生交互、高精度输入、现代 GLX Skia 渲染API 自愈恢复、完整 ICCCM 剪贴板及 D-Bus 系统服务集成进行全面升级，带来出站/入站完整 Xdnd v5 拖放与 `INCR` 分片重组、XInput2 2.2+ 精确触控板平滑滚动与 `libXcursor.so.1` 高分屏主题光标、非拉丁键盘布局 Group-0 拉丁快捷键与固定参数安全 XIM、`_NET_WM_PING` 合成器保活与进程内模态宿主拦截、现代 GLX `glXChooseFBConfig` / `glXCreateContextAttribsARB` 与上下文丢失自愈恢复、完整 ICCCM `X11Clipboard`，以及真正基于 D-Bus `org.kde.StatusNotifierItem`（SNI）+ `com.canonical.dbusmenu` 的 Linux 托盘、非阻塞 XDG Portal 文件对话框、D-Bus `SettingChanged` + KDE `kdeglobals` 实时主题检测与 XRandR 逐屏刷新率/热插拔监听。

### Xdnd v5 双向拖放与富格式 `INCR` 重组（`X11XdndManager`）
- **出站 Xdnd v5 拖放源循环（Outbound Xdnd v5 Source Drag Loop）**：
  - 在 `X11XdndManager` 中实现完整的出站 Xdnd v5 拖放源协议事件循环，支持跨进程窗口探测、状态协商、动作反馈与投放完成确认；
- **富格式入站接收与 `INCR` 分片重组**：
  - 全面支持 `text/uri-list`、HTML、PNG 与 RTF 等富格式入站拖放数据解析，并完整实现 ICCCM `INCR` 大负载增量属性传输重组，确保大型数据与多格式负载在 Linux 桌面应用间可靠流转。

### 高精度触控板滚动、高分屏主题光标、键盘布局与安全 XIM（XInput2, `libXcursor`, Keyboard & XIM）
- **XInput2 2.2+ 精确触控板平滑滚动（`X11SmoothScrollTracker`）**：
  - 新增 `X11SmoothScrollTracker`，接入 XInput2 2.2+ 滚动评估器（Scroll Valuators）精确追踪触控板像素级平滑滚动增量；
- **`libXcursor.so.1` 高分屏主题光标（`X11CursorThemeHelper`）**：
  - 新增 `X11CursorThemeHelper`，通过 `libXcursor.so.1` 按当前显示器 HiDPI 缩放比例动态加载与系统主题一致的高清光标资源；
- **非拉丁键盘布局 Group-0 拉丁快捷键（`X11KeyboardLayoutHelper`）**：
  - 新增 `X11KeyboardLayoutHelper`，在俄语、希腊语、中文或其它非拉丁键盘布局激活时自动解析 Group-0 拉丁键位，确保 `Ctrl+C` / `Ctrl+V` / `Ctrl+Z` 等全局快捷键行为始终准确无误；
- **规范化本地化与固定参数安全 XIM 输入法**：
  - 初始化阶段调用 `setlocale(LC_CTYPE, "")`，在主事件循环顶层接入 `XFilterEvent` 拦截输入法事件，并采用固定参数签名安全调用 XIM 接口，彻底消除跨架构变参 ABI 风险并完善多语言输入法兼容性。

### X11 窗口生命周期、模态阻塞、能力接口与原生弹窗（Windowing, Modal Blocking, Capabilities & `X11OsPopupWindow`）
- **`_NET_WM_PING` 合成器保活与进程内模态宿主拦截**：
  - 原生响应 EWMH `_NET_WM_PING` 协议，避免合成器与窗口管理器误判长时操作窗口为无响应；
  - 实现进程内模态窗口（Modal Dialog）对宿主窗口输入事件的精确拦截与焦点导回；
- **窗口最大尺寸约束与提醒能力接口**：
  - 实现 `IWindowSizeConstraintsCapability`，将 `MaxWidth` / `MaxHeight` 约束映射至 X11 `WM_NORMAL_HINTS` 的 `PMaxSize` 标志位；
  - 实现 `IWindowAttentionCapability`，通过发送 `_NET_WM_STATE_DEMANDS_ATTENTION` 客户端消息在 Linux 任务栏/面板触发原生窗口提醒高亮；
- **增强型 `X11OsPopupWindow`**：
  - 为 `X11OsPopupWindow` 完整接入指针捕获（Pointer Grab）、`XShape` 非矩形裁剪/输入区域及基于 `X11CursorThemeHelper` 的高分屏主题光标支持。

### 现代 GLX 与 Skia 渲染API 自愈式上下文恢复（Modern GLX & Self-Healing Context Recovery）
- **现代 GLX `glXChooseFBConfig` / `glXCreateContextAttribsARB`**：
  - 升级 `X11GlxEglPresenter` 与 `X11PresenterFactory`，采用现代 GLX `glXChooseFBConfig` 与 `glXCreateContextAttribsARB` 协商兼容的硬件加速帧缓冲与 OpenGL 上下文配置；
- **自愈式上下文丢失恢复（Self-Healing Context-Loss Recovery）**：
  - 实时检测 GLX / EGL 上下文丢失、图形表面失效与呈现错误，自动清理失效状态并重建图形上下文及 Skia 渲染API 表面资源，在无法恢复硬件路径时安全回退，保障连续无感渲染体验。

### 完整 ICCCM `X11Clipboard`（Full ICCCM Clipboard）
- **大负载出站 `INCR` 传输与 `PRIMARY` 选区**：
  - 在 `X11Clipboard` 中实现超过 256 KB 数据的出站 `INCR` 分块增量传输协议，并完整支持 X11 `PRIMARY` 选区（鼠标中键粘贴）与 `CLIPBOARD` 选区；
- **`TIMESTAMP`、`SAVE_TARGETS` 移交与富格式数据**：
  - 支持 ICCCM `TIMESTAMP` 请求与应用退出时的 `SAVE_TARGETS` 剪贴板管理器移交协议，防止退出后剪贴板内容丢失；原生支持 HTML、RTF 与 PNG 等富格式剪贴板读写。

### D-Bus SNI 托盘、非阻塞 Portal、实时主题与 XRandR 多屏（D-Bus SNI Tray, Portal, Live Theme & XRandR）
- **真实 D-Bus SNI 托盘与 `dbusmenu` 菜单（`LinuxTrayIcon`）**：
  - 重构 `LinuxTrayIcon`，原生实现 D-Bus `org.kde.StatusNotifierItem`（SNI）协议与 `com.canonical.dbusmenu` 菜单导出，适配现代 GNOME（AppIndicator）、KDE Plasma、XFCE 与 Wayland/X11 桌面环境，并保留经典 XEmbed 系统托盘回退路径；
- **非阻塞 XDG Portal 文件对话框与覆盖确认保护（`LinuxFileDialogProvider`）**：
  - 升级 `LinuxFileDialogProvider`，在等待 XDG Desktop Portal 异步响应期间持续泵送主 UI 事件循环以彻底消除窗口假死，同时保留文件保存对话框的原生覆盖确认提示行为；
- **D-Bus `SettingChanged` 实时主题监听与 KDE `kdeglobals` 解析（`LinuxSystemThemeProvider`）**：
  - 升级 `LinuxSystemThemeProvider`，通过 D-Bus 实时订阅 XDG Portal `SettingChanged` 信号响应深浅色与强调色切换，并内置 KDE `kdeglobals` 配置文件解析器完善 Plasma 桌面主题识别；
- **XRandR 逐屏刷新率与热插拔事件（`X11ScreenProvider`）**：
  - 升级 `X11ScreenProvider`，精确读取 XRandR 各显示器原生刷新率并监听显示器连接、断开与模式变更热插拔事件，实时刷新多屏拓扑。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.7.0-rc.3`。

---

## [V0.7-RC2] (0.7.0-rc.2) - 2026-12-15

**MacUI.Sharp** V0.7 系列 Windows（Win32）原生体验深度打磨与自愈式图形候选版（对应 NuGet 包版本 `0.7.0-rc.2` / Series 0.7 Windows (Win32) Native Polish & Self-Healing Graphics）：围绕 Windows（Win32）桌面原生交互、高精度输入、Skia 渲染API 故障自愈及系统外壳集成进行全面升级，带来 Windows 11 贴靠布局（Snap Layouts）、最大窗口尺寸约束与任务栏提醒/角标自动恢复、高精度触控板平滑滚轮与增强型 CJK 输入法、自愈式 ANGLE / WGL 图形上下文恢复与软件 DIB 自动回退、Vista+ NativeAOT 安全 COM 文件对话框与富格式 OLE 拖放/剪贴板，以及 `NOTIFYICON_VERSION_4` 高分屏托盘图标、Win 8.1+ 逐屏 DPI 感知与高对比度/DWM 强调色检测。

### Windows 原生窗口行为、尺寸约束与任务栏提醒（Win11 Snap Layouts, Size Constraints & Taskbar Attention）
- **Windows 11 贴靠布局支持（`MacHitTestResult.MaximizeButton` → `HTMAXBUTTON`）**：
  - 在自绘无边框标题栏命中测试路径中新增 `MacHitTestResult.MaximizeButton` 并映射至 Win32 `HTMAXBUTTON`，鼠标悬停于最大化按钮时原生触发 Windows 11 Snap Layouts 贴靠布局浮窗；
- **最大窗口尺寸约束（`MaxWidth` / `MaxHeight` via `IWindowSizeConstraintsCapability`）**：
  - 引入 `IWindowSizeConstraintsCapability` 平台能力并在 Win32 `WM_GETMINMAXINFO` 处理中完整接入 `MaxWidth` 与 `MaxHeight` 上限约束，配合最小尺寸限制精确控制窗口缩放边界；
- **窗口提醒与任务栏叠加角标（`IWindowAttentionCapability`）**：
  - 新增 `IWindowAttentionCapability` 能力接口，通过 `FlashWindowEx` 实现任务栏图标闪烁提醒，并集成 `ITaskbarList3::SetOverlayIcon` 动态显示任务栏叠加角标；
  - 监听 `TaskbarButtonCreated` 系统广播消息，在 Windows 资源管理器（Explorer）重启后自动重新注册任务栏接口并恢复叠加角标状态。

### 高精度触控板滚轮与增强型 CJK 输入法（Precision Touchpad Wheel & Rich CJK IME）
- **高精度触控板 sub-120 增量滚轮与 `SPI_GETWHEELSCROLLLINES` 联动**：
  - 支持精确触控板与高分辨率鼠标上报的 sub-120（小于 `WHEEL_DELTA = 120`）细粒度 `WM_MOUSEWHEEL` / `WM_MOUSEHWHEEL` 滚轮增量按比例缩放，并读取 `SPI_GETWHEELSCROLLLINES` 系统配置动态校准滚动步进；
- **丰富 CJK IME 组合输入与候选窗精准定位**：
  - 完整解析 `GCS_COMPATTR` 与 `GCS_COMPCLAUSE` 输入法组合属性与分句信息，精准呈现未转换/目标转换/已转换分句下划线样式；
  - 响应 `WM_IME_REQUEST` 的 `IMR_QUERYCHARPOSITION` 查询以向系统输入法返回精确字符位置，并通过 `ImmSetCompositionFontW` 同步编辑区字体度量，确保中文、日文与韩文候选窗及内联组合排版自然对齐。

### 自愈式图形渲染API 恢复与软件 DIB 自动回退（Self-Healing ANGLE & WGL Recovery with Software DIB Fallback）
- **ANGLE 设备丢失自愈（`EGL_CONTEXT_LOST` / DXGI Device Reset）**：
  - 在 ANGLE（EGL / Direct3D）硬件加速 Skia 渲染API 路径中实时监测 `EGL_CONTEXT_LOST` 及底层 DXGI 设备重置事件，自动释放失效渲染表面与 `GRContext` 并重建图形上下文与帧缓冲资源；
- **WGL 健壮性重置检测（`glGetGraphicsResetStatusARB`）**：
  - 在 WGL（OpenGL）渲染API 路径接入 `glGetGraphicsResetStatusARB` 图形重置状态检测，发生 GPU 驱动重置、TDR 超时或远程桌面会话切换时自动触发无感恢复；
- **自动软件 DIB 回退（Automatic Software DIB Fallback）**：
  - 当硬件图形上下文无法立即重建时，自动平滑回退至 Win32 Software DIB 软渲染路径维持 Skia 渲染API 正常绘制与界面可用性，杜绝黑屏或崩溃。

### NativeAOT 安全 COM 对话框、富格式 OLE 拖放与剪贴板（Vista+ COM Dialogs, Rich OLE DnD & `Win32Clipboard`）
- **Vista+ NativeAOT 安全 COM 文件对话框（`IFileOpenDialog` & `IFileSaveDialog`）**：
  - 基于无反射、零动态代理的 NativeAOT 安全 COM 互操作封装 Vista+ 现代 `IFileOpenDialog` 与 `IFileSaveDialog` 文件打开/保存对话框，全面兼容 `.NET 4.8` 与 `.NET 8`–`.NET 11` `PublishAot=true`；
- **富格式 OLE 拖放与增强型 `Win32Clipboard`**：
  - 扩展 OLE 拖放（Drag-and-Drop）与 `Win32Clipboard` 数据交换能力，原生支持 `CF_HTML`、RTF、PNG 图像及自定义剪贴板格式读写；
  - 在 `Win32Clipboard` 中内置 `OpenClipboard` 锁竞争自动重试机制，显著提升多应用并发访问剪贴板时的稳定性。

### 高分屏托盘图标、逐屏 DPI 感知与系统主题增强（HiDPI Tray Icon, Per-Monitor DPI & Theme Detection）
- **`NOTIFYICON_VERSION_4` 高分屏 `Win32TrayIcon` 与防溢出菜单**：
  - 将 `Win32TrayIcon` 升级至 `NOTIFYICON_VERSION_4` 协议，完善高分屏图标适配、精确回调坐标及基于显示器工作区边界裁剪（Work-Area Clamped）的弹出菜单，避免托盘菜单越出屏幕边界或被任务栏遮挡；
- **Windows 8.1+ `GetDpiForMonitor` 逐屏 DPI 感知（`Win32ScreenProvider` & `Win32OsPopupWindow`）**：
  - 在 `Win32ScreenProvider` 与 `Win32OsPopupWindow` 中接入 Windows 8.1+ `GetDpiForMonitor` 逐显示器 DPI 查询，确保混搭不同缩放比例多屏环境下的显示器指标、原生弹窗尺寸与锚点定位精准一致；
- **高对比度模式与 DWM 系统强调色检测（`Win32SystemThemeProvider`）**：
  - 升级 `Win32SystemThemeProvider`，原生检测 Windows 高对比度（High Contrast）无障碍主题状态与 DWM 系统强调色（Accent Color）变更，使应用主题配色与系统外观实时同步。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.7.0-rc.2`。

---

## [V0.7-RC1] (0.7.0-rc.1) - 2026-12-15

**MacUI.Sharp** V0.7 系列 Linux 原生 Wayland 生产级协议栈首个候选版（对应 NuGet 包版本 `0.7.0-rc.1` / Series 0.7 Linux Native Wayland Production Protocol Stack）：面向 Linux 原生 Wayland 桌面生态与 Skia 渲染API 完成生产级协议栈构建，带来合成器驱动帧同步（`wl_surface::frame` / `wl_callback` + `eglSwapInterval(0)`）、`IPointerCaptureLossCapability` 与 `IImeCompositionCapability` 平台能力抽象、多显示器 `wl_output` v4 与 `wp_fractional_scale_manager_v1` / `wp_viewporter` 分数倍 HiDPI 缩放及全新 `WaylandScreenProvider`，并全面实现原生光标、OS 原生弹窗、剪贴板与文件拖放、原生输入法、XDG Portal 窗口句柄导出、定时器按键重复、安全键映射与死键组合输入以及高精度平滑滚轮。

### 原生 Wayland 合成器帧同步与平台能力扩展（Compositor Frame Pacing & Platform Capabilities）
- **合成器驱动帧同步（`wl_surface::frame` / `wl_callback` + `eglSwapInterval(0)`）**：
  - 在 Linux 原生 Wayland EGL / Skia 渲染API 路径中接入 `wl_surface::frame` 与 `wl_callback` 合成器帧回调节拍，并配合 `eglSwapInterval(0)` 避免阻塞式交换卡顿与多窗口事件循环饥饿，实现低延迟且与合成器刷新周期精准对齐的稳定帧调度；
- **新增平台能力接口（`IPointerCaptureLossCapability` & `IImeCompositionCapability`）**：
  - 引入 `IPointerCaptureLossCapability` 能力接口，使跨平台控件树在合成器或窗口系统主动取消/丢失指针捕获时能够可靠感知并重置拖拽与按压状态；
  - 引入 `IImeCompositionCapability` 能力接口，为文本编辑器与原生输入法协议之间建立统一的组合预编辑（Pre-edit）、提交文本与光标候选区域同步契约。

### 多显示器与分数倍 HiDPI 缩放（Multi-Monitor `wl_output` v4, Fractional Scaling & `WaylandScreenProvider`）
- **`wl_output` v4、`wp_fractional_scale_manager_v1` 与 `wp_viewporter` 分数倍缩放**：
  - 完整解析 `wl_output` v4 显示器物理几何、逻辑名称、缩放与刷新信息，并接入 `wp_fractional_scale_manager_v1` 与 `wp_viewporter` 协议以支持 125%、150%、175% 等任意分数倍（Fractional）HiDPI 精确渲染，配合 Skia 渲染API 输出清晰无模糊界面；
- **全新多屏枚举提供器 `WaylandScreenProvider`**：
  - 新增 `WaylandScreenProvider`，向上层框架提供原生 Wayland 环境下的多显示器边界、工作区、主屏与逐屏 DPI 缩放因子查询能力。

### 原生光标、OS 弹窗、剪贴板与拖放（Cursors, OS Popups, Clipboard & Drag-and-Drop）
- **原生 Wayland 光标协议与经典回退（`wp_cursor_shape_manager_v1` & `libwayland-cursor.so.0`）**：
  - 优先通过 `wp_cursor_shape_manager_v1` 向合成器请求系统主题一致的原生光标形态，并在不支持该扩展的合成器上自动回退至 `libwayland-cursor.so.0` 主题光标加载；
- **OS 原生弹窗窗口（`WaylandOsPopupWindow` via `xdg_popup` + `xdg_positioner`）**：
  - 新增基于 `xdg_popup` 与 `xdg_positioner` 的 `WaylandOsPopupWindow`，支持菜单、下拉浮层与上下文弹窗的合成器级定位约束、越界翻转（Flip）与锚点对齐；
- **剪贴板与 `text/uri-list` 拖放（`wl_data_device_manager` / `WaylandClipboardAndDnd`）**：
  - 新增 `WaylandClipboardAndDnd`，基于 `wl_data_device_manager` 实现 Wayland 原生剪贴板读写及 `text/uri-list` 文件拖放（Drag-and-Drop）全流程支持。

### 原生输入法、XDG Portal 句柄导出与键盘/滚轮输入协议（IME, Portal Export, Keyboard & Precision Scroll）
- **原生 Wayland 输入法（`zwp_text_input_v3` via `WaylandTextInputManager`）**：
  - 新增 `WaylandTextInputManager`，实现 `zwp_text_input_v3` 协议下的输入法启用/停用、预编辑组合串（Pre-edit）、文本提交与光标矩形同步，兼容 Fcitx5、IBus 等主流 Linux 输入法框架；
- **XDG Portal 窗口句柄导出（`zxdg_exporter_v2` via `WaylandForeignExporter`）**：
  - 新增 `WaylandForeignExporter`，通过 `zxdg_exporter_v2` 协议导出父窗口句柄（Foreign Handle），使 XDG Desktop Portal 文件对话框与系统原生对话窗能够正确以父窗口为模态宿主；
- **定时器按键重复、安全键映射、死键组合与高精度滚轮**：
  - 新增 `WaylandKeyRepeatController`，依据 `wl_keyboard::repeat_info` 参数提供精准的定时器驱动按键重复（Key Repeat）分发；
  - 升级 XKB 键映射初始化路径，使用安全的 `xkb_keymap_new_from_buffer` 替代不安全字符串读取，并接入 `xkb_compose_state` 完整支持欧洲语系及多语言死键（Dead Keys）组合输入；
  - 支持 `wl_pointer` v8 `axis_value120` 高精度平滑滚轮事件，精准还原高分辨率鼠标滚轮与触控板细腻滚动体验。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.7.0-rc.1`。

---

## [V0.6-RC4] (0.6.0-rc.4) - 2026-12-15

**MacUI.Sharp** V0.6 系列最终冻结候选版（对应 NuGet 包版本 `0.6.0-rc.4` / Series 0.6 Freeze）：面向 V0.6 系列国际化排版、矢量图形与 Skia 渲染API 性能升级完成全链路收口与冻结验证，新增 `benchmarks/MacUI.Sharp.Benchmarks` BenchmarkDotNet 性能基准套件（含 `--smoke` 快速冒烟模式），落地 V0.6 端到端视觉与性能回归测试门禁（`V06RC4Series06FreezeAndVisualRegressionTests`），扩展 `MacUI.Sharp.AotSmoke` NativeAOT 冒烟验证覆盖范围，升级 Studio Demo 展示页（`GlassAndDisplayPage` 与 `OverviewPage`），并完成全站 VitePress 与 README 双语文档同步。

### BenchmarkDotNet 性能基准套件（`benchmarks/MacUI.Sharp.Benchmarks`）
- **新增多维度基准工程 `benchmarks/MacUI.Sharp.Benchmarks`**：
  - 覆盖**文本排版与 BiDi 双向布局**（Text Layout & BiDi）核心热路径测量与塑形基准；
  - 覆盖**液态玻璃与矢量 / SVG / PDF 渲染API**（Liquid Glass & Vector / SVG / PDF）离屏绘制与导出吞吐基准；
  - 覆盖 **10 万行 DataGrid 与动画**（100k DataGrid & Animations）大数据量虚拟化滚动及帧率性能基准；
  - 内置 `--smoke` 快速验证模式，支持在本地与 CI 环境中快速校验全部基准用例可执行且无功能回归。

### 端到端视觉与性能回归门禁及 NativeAOT 冒烟扩展（Visual / Performance Regression Gate & NativeAOT Smoke）
- **V0.6 系列端到端视觉与性能回归门禁（`V06RC4Series06FreezeAndVisualRegressionTests`）**：
  - 新增 `V06RC4Series06FreezeAndVisualRegressionTests` 综合测试门禁，对 V0.6 系列文本排版、矢量与图像渲染API、液态玻璃视觉一致性及性能预算建立端到端自动化冻结守护；
- **扩展 NativeAOT 冒烟验证覆盖（`MacUI.Sharp.AotSmoke`）**：
  - 进一步扩展 `MacUI.Sharp.AotSmoke` 原生发布冒烟工程的测试覆盖面，确保 V0.6 系列新增 API、字体/排版路径、矢量渲染API 与平台互操作在 `.NET 8`–`.NET 11` 下持续通过真实 `PublishAot=true` / `PublishTrimmed=true` 验证。

### Studio Demo 展示页升级与全站文档同步（Demo Showcase & Documentation Sync）
- **Studio Demo 展示页更新（`GlassAndDisplayPage` & `OverviewPage`）**：
  - 升级 `GlassAndDisplayPage` 与 `OverviewPage`，直观展示 V0.6 系列的光学液态玻璃折射效果、高 DPI 视觉特性与核心能力概览；
- **VitePress 与 README 全量文档同步**：
  - 同步刷新仓库 README、NuGet 展示文档与 VitePress 双语文档站点，完整涵盖 V0.6 冻结版本的 Skia 渲染API、国际化排版、矢量/SVG/PDF、性能基准与 NativeAOT 支持说明。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.6.0-rc.4`。

---

## [V0.6-RC3] (0.6.0-rc.3) - 2026-12-15

**MacUI.Sharp** V0.6 系列 Skia 渲染API 深度性能优化、光学液态玻璃着色器与大文档视口裁剪候选版（对应 NuGet 包版本 `0.6.0-rc.3` / Series 0.6 Skia Rendering API Performance, Optical Liquid Glass Shaders & Large-Document Viewport Culling）：聚焦高帧率渲染热路径与内存零分配治理，全面升级 `SkiaTextMeasurer` 布局缓存与 `SkiaMacCanvas` 左对齐零预测量文本绘制，推出九宫格阴影位图缓存、渐变 `SKShader` LRU 缓存、零分配超椭圆路径复用及 HarfBuzz 塑形 LRU 缓存与缓冲池，新增可选 `SKRuntimeEffect` SkSL 光学液态玻璃折射边缘着色器，彻底消除 `MacGenieEffectRenderer` 的 `[ThreadStatic]` 原生泄漏与每帧网格分配，接入动态 DPI 变化全缓存失效联动与 Windows / Linux 真实显示器次像素排列检测，并为 `MacTextArea` 与 `MacMarkdownView` 引入折行/块级布局缓存与视口裁剪。

### 文本排版测量与零预测量绘制优化（`SkiaTextMeasurer` & Zero-Pre-Measure `SkiaMacCanvas`）
- **`SkiaTextMeasurer` Measure→DrawText 缓存命中对齐与 `O(N)` 增量折行**：
  - 对齐测量阶段（`Measure`）与绘制阶段（`DrawText`）的文本布局缓存键，避免同一段落在单帧内重复触发塑形与折行计算；
  - 将长段落软折行升级为 `O(N)` 增量段落折行算法，彻底消除此前 256 字符以上的缓存失效断崖（Cache Cliff），大幅降低长文本排版 CPU 耗时；
  - 新增单行文本度量与光标字素簇（Caret Cluster）几何缓存，显著加速高频光标移动、选区高亮与命中测试响应；
- **左对齐 `SkiaMacCanvas` 零预测量文本渲染**：
  - 在 `SkiaMacCanvas` 左对齐文本绘制路径中去除冗余的前置全量宽度预测量步骤，实现零预测量直出绘制，降低列表、表格与密集标签界面的每帧文本开销。

### Skia 渲染API 缓存体系与零分配塑形优化（9-Slice Shadow, Shader LRU, Squircle & HarfBuzz Pooling）
- **九宫格阴影位图缓存（`SkiaShadowBitmapCache.TryAcquireNineSliceShadow`）**：
  - 新增支持九宫格（9-Slice）拉伸复用的阴影位图缓存 `SkiaShadowBitmapCache.TryAcquireNineSliceShadow`，不同尺寸但圆角/模糊参数一致的卡片、弹窗与按钮共享同一阴影图元，避免大尺寸阴影重复离屏高斯模糊与显存膨胀；
- **渐变 `SKShader` LRU 缓存（`SkiaGradientShaderCache`）**：
  - 引入按容量上限管理的渐变着色器 LRU 缓存 `SkiaGradientShaderCache`，缓存复用高频线性/径向渐变 `SKShader` 原生句柄，显著减少每帧原生着色器创建与销毁；
- **零分配超椭圆路径构造（`SquirclePathBuilder.BuildInto`）**：
  - 为苹果连续曲率圆角（Squircle）路径构造器新增 `SquirclePathBuilder.BuildInto` 原地复用写入接口，彻底消除按钮、卡片与玻璃面板高频重绘时的临时 `SKPath` 分配；
- **`SkiaHarfBuzzTextShaper` LRU 缓存与 `HarfBuzzSharp.Buffer` 对象池**：
  - 为 `SkiaHarfBuzzTextShaper` 新增塑形结果 LRU 缓存及可复用 `HarfBuzzSharp.Buffer` 对象池，避免每帧重复创建原生 HarfBuzz 缓冲区并降低复杂多语种与连字文本塑形延迟。

### 光学液态玻璃 SkSL 着色器与神灯特效零泄漏治理（Optical Liquid Glass SkSL & `MacGenieEffectRenderer`）
- **可选 `SKRuntimeEffect` SkSL 光学液态玻璃折射边缘（`SkiaLiquidGlassShader`）**：
  - 新增基于 Skia `SKRuntimeEffect` / SkSL 运行时着色器的光学液态玻璃折射边缘渲染器 `SkiaLiquidGlassShader`，在液态玻璃表面边缘呈现真实的菲涅耳高光与折射色散质感；
  - 在 `MacConfig` 中开放 `LiquidGlassRefractionEnabled` 开关与 `LiquidGlassRefractionStrength` 强度调节属性，便于按硬件性能与视觉需求按需启用与微调；
- **`MacGenieEffectRenderer` 消除 `[ThreadStatic]` 原生泄漏与每帧网格分配**：
  - 重构神奇效果（Genie Effect）最小化/还原动画渲染器 `MacGenieEffectRenderer`，彻底移除导致非托管原生资源滞留的 `[ThreadStatic]` 缓存，并复用网格与顶点缓冲以消除动画期间的每帧托管网格/顶点数组分配。

### 动态 DPI 缓存联动与真实显示器次像素几何检测（Dynamic DPI Invalidation & Subpixel Geometry）
- **动态 DPI 变更全缓存失效联动（`MacConfig.DpiScaleChanged` → `SkiaResourceCaches.OnDpiScaleChanged`）**：
  - 打通 `MacConfig.DpiScaleChanged` 与 `SkiaResourceCaches.OnDpiScaleChanged` 联动通知，当窗口跨不同缩放比显示器拖拽或系统 DPI 动态调整时自动失效并重建受缩放比影响的位图、字体度量与渲染缓存，确保跨屏切换始终锐利清晰；
- **真实显示器次像素几何排列检测（Win32 ClearType & Linux `Xft.rgba`）**：
  - 接入真实操作系统级显示器次像素几何排列探测：Windows 端读取 Win32 ClearType 像素排列方向（RGB / BGR），Linux 端解析 `Xft.rgba` 配置，为 Skia 渲染API 提供精确的 `SKPixelGeometry` 以消除次像素抗锯齿彩边。

### 大文档编辑器与 Markdown 布局缓存及视口裁剪（`MacTextArea` & `MacMarkdownView`）
- **折行 / 块级布局缓存与视口裁剪（Viewport Culling）**：
  - 为多行文本编辑器 `MacTextArea` 引入缓存折行布局模型与可见视口裁剪，仅渲染当前滚动窗口内的可见文本行，大幅提升万行级大文本编辑与滚动流畅度；
  - 为 `MacMarkdownView` 引入块级（Block）布局缓存与视口裁剪机制，滚动浏览长篇技术文档时跳过不可见块的重复排版与绘制，保持稳定高帧率。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.6.0-rc.3`。

---

## [V0.6-RC2] (0.6.0-rc.2) - 2026-12-15

**MacUI.Sharp** V0.6 系列矢量图形、SVG、图像解码与多格式导出候选版（对应 NuGet 包版本 `0.6.0-rc.2` / Series 0.6 Vector Graphics, SVG, Image Decoding & Multi-Format Export）：全面升级 Skia 矢量渲染API、SVG 解析与渲染能力、图像解码缓存及多格式导出体系，带来完整 `IMacVectorCanvas` 矢量渲染API 与零分配路径/图标几何缓存、`MacSvgDocument` 进阶特性与全新 `MacDrawingSurface` 自定义矢量控件、按字节预算管理的 LRU `SkiaImageCache`、EXIF 自动方向矫正、降采样解码、流式 O(1) 缓冲动图与 APNG 支持、异步 `MacImage` 加载（含协作取消与淡入过渡），以及支持 PNG / WebP / JPEG / 矢量 SVG / 多页矢量 PDF 的多格式 `SkiaSnapshotExporter`。

### 矢量渲染API 与零分配几何缓存（`IMacVectorCanvas` & Zero-Allocation Path / Icon Caching）
- **完整 `IMacVectorCanvas` 矢量渲染API（Full Vector Rendering API）**：
  - 完整开放 `ClipPath` 任意矢量路径裁剪、`EvenOdd` 奇偶填充规则、`MacStrokeStyle`（虚线模式、线端帽 Cap、拐角连接 Join、斜接限制 Miter 与渐变描边）、`MacMatrix2D` 2D 仿射矩阵变换以及 `MacBlendMode` 图层混合合成能力，满足复杂数据可视化、自定义绘图与设计工具场景；
- **零分配缓存 `SKPath` 与 342 个内置 `MacIconGlyph` 图标几何缓存**：
  - 在 Skia 渲染API 中引入零分配（Zero-Allocation）复用缓存 `SKPath` 机制，并对全部 **342 个**内置苹果风格 `MacIconGlyph` 矢量图标几何数据进行预构建与缓存复用，显著降低高频重绘时的托管堆分配与路径重建开销。

### 进阶 SVG 引擎与自定义矢量控件（Upgraded `MacSvgDocument`, `MacDrawingSurface` & Icon Controls）
- **`MacSvgDocument` 渲染能力全面升级**：
  - 扩展 SVG 解析与渲染API 对接，原生支持 `fill-rule="evenodd"`、`<clipPath>` 路径裁剪、`stroke-dasharray` 虚线描边、渐变描边（Gradient Strokes）、`matrix()` / `skewX()` / `skewY()` 仿射变换以及混合模式（Blend Modes）；
- **全新 `MacDrawingSurface` 自定义矢量绘图控件与图标扩展**：
  - 新增 `MacDrawingSurface` 自定义矢量控件，直接向应用层暴露 `IMacVectorCanvas` 回调以自由绘制高 DPI 矢量图形与交互式画布；
  - 为 `MacIconButton` 新增 `SvgIcon` 与 `ImageIcon` 属性支持图标来源自由切换，并为 `MacSvgIcon` 新增 `SvgMarkup` 属性支持内联 SVG 标记字符串直接渲染。

### 图像解码、LRU 内存缓存与流式动图（Image Decoding, LRU Cache, Streaming Animation & Async `MacImage`）
- **按字节预算管理的 LRU `SkiaImageCache`（默认 192 MB）**：
  - 新增基于实际像素字节占用预算（默认 192 MB）的 LRU 图像缓存 `SkiaImageCache`，在海量图片列表与相册场景下精确控制原生显存/内存峰值并自动淘汰冷资产；
- **EXIF 自动方向矫正、降采样解码与异步图像源**：
  - 解码阶段原生支持 EXIF 方向元数据自动旋转/翻转矫正及按目标尺寸降采样解码（Downsampled Decoding），避免超大原图解码内存飙升；
  - 新增 `MacImageSource.FromFileAsync` 与 `MacImageSource.FromStreamAsync` 异步解码入口，防止大文件 I/O 与图像解码阻塞 UI 线程；
- **流式 O(1) 缓冲动图 `IMacStreamingAnimatedImage` 与 APNG 支持**：
  - 推出 `IMacStreamingAnimatedImage` 流式动图接口与解码实现，采用恒定 O(1) 帧缓冲按需解码播放长动图，并原生补齐 APNG 动图格式支持；
- **异步 `MacImage` 加载（协作取消与平滑淡入）**：
  - 升级 `MacImage` 控件支持异步图像加载、视觉树卸载或源切换时的自动取消（Cancellation）以及解码完成后的平滑淡入（Fade-In）过渡效果。

### 多格式快照与矢量导出（Multi-Format `SkiaSnapshotExporter`）
- **栅格与矢量全格式导出（PNG / WebP / JPEG / Vector SVG / Multi-Page Vector PDF）**：
  - 升级 `SkiaSnapshotExporter` 为多格式导出引擎，除标准 **PNG** 外全面支持 **WebP**、**JPEG** 栅格图像导出，并新增基于 `SKSvgCanvas` 的无损**矢量 SVG** 导出及基于 `SKDocument.CreatePdf` 的**多页矢量 PDF** 文档导出，可直接将控件树、报表或画布输出为高质量打印与设计资产。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）与 Windows（Win32）/ Linux（X11 / 原生 Wayland）双平台保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.6.0-rc.2`。

---

## [V0.6-RC1] (0.6.0-rc.1) — 2026-12-15

**MacUI.Sharp** V0.6 系列国际化排版与富文本首个候选版（对应 NuGet 包版本 `0.6.0-rc.1` / Series 0.6 International Typography & Rich Text）：围绕 Skia / HarfBuzz 渲染API 与全套文本编辑控件展开国际化排版与富文本能力跃升，带来 Unicode 双向文本（UAX #9 BiDi）RTL 与混合方向塑形及光标命中测试、原子化 ZWJ 彩色 Emoji 与组合音符字素簇、韩文 / 日文 / 中文文字系统感知字体回退、`MacFontSlant` 斜体与 CJK 合成斜体、`MacTextDecorations` 装饰线、`MacFormattedText` 与 `MacRichTextBlock` 多片段内联富文本（含选区与超链接）、`MacFontRegistry` 自定义/嵌入式字体加载、`OpenTypeFeatures` 与 `MacCodeEditor` 连字渲染、GFM Markdown 删除线与任务列表，以及全文本编辑器的字素簇与按词光标导航升级。

### 国际化文本排版、双向布局与多语种字体回退（International Typography, Unicode BiDi & Script-Aware Fallback）
- **Unicode 双向文本（UAX #9 BiDi）RTL 与混合方向塑形及命中测试**：
  - 在文本布局与 Skia / HarfBuzz 渲染API 中实现遵循 Unicode UAX #9 的双向分段、视觉重排与从右到左（RTL）/ 混合方向塑形，同步补齐双向文本下的精准光标位置计算与点击命中测试（Hit-Testing）；
- **原子化 ZWJ 彩色 Emoji 与组合音符字素簇（Grapheme Clusters）**：
  - 将 ZWJ 零宽连字彩色 Emoji、肤色修饰符、国旗区域指示符及组合变音符号（Combining Marks）作为原子字素簇统一处理，确保 Skia 渲染API 绘制、宽度测量、软折行与文本选区不再拆断复杂 Emoji 或组合音标；
- **韩文 / 日文 / 中文文字系统感知字体回退（CJK Script-Aware Font Fallback）**：
  - 新增按韩文（Hangul）、日文（Kana / Kanji）与中文（CJK）文字系统自动感知的智能字体回退策略，在 Windows（Win32）与 Linux（X11 / 原生 Wayland）下自动匹配各语种地道字形，避免混排时字体风格错配。

### 字体样式、文本装饰、自定义字体与 OpenType 特性（Font Slant, Decorations, Custom Fonts & OpenType）
- **`MacFontSlant` 斜体 / 倾斜与 CJK 合成斜体**：
  - 新增 `MacFontSlant`（`Normal` / `Italic` / `Oblique`）字体倾斜样式支持，对缺少原生斜体字形的中日韩（CJK）字体自动应用平滑的合成斜体变换，保证多语种斜体排版视觉一致；
- **`MacTextDecorations` 文本装饰线体系**：
  - 新增 `MacTextDecorations` 文本装饰标志，原生支持下划线（`Underline`）、删除线（`Strikethrough`）与上划线（`Overline`）及其自由组合，并随字体基线、字号与 DPI 精准对齐绘制；
- **`MacFontRegistry` 自定义与嵌入式字体加载**：
  - 新增 `MacFontRegistry` 全局字体注册中心，支持从本地文件路径、流或程序集嵌入式资源动态加载自定义字体（TTF / OTF 等），并直接接入 Skia 渲染API 字体解析与缓存体系；
- **OpenType `OpenTypeFeatures` 与 `MacCodeEditor` 编程连字**：
  - 新增 `OpenTypeFeatures` 支持标准 OpenType 排版特性开关配置，并将连字（Ligatures）特性接入 `MacCodeEditor`，在等宽代码字体下清晰呈现 `=>`、`!=`、`===`、`->` 等编程连字。

### 富文本控件、GFM Markdown 与编辑器光标导航（Rich Text, GFM Markdown & Editor Caret Navigation）
- **多片段内联富文本模型与控件（`MacFormattedText` & `MacRichTextBlock`）**：
  - 全新推出多片段（Multi-Span）内联富文本模型 `MacFormattedText` 及配套展示控件 `MacRichTextBlock`，支持在连续段落与自动换行中混排不同字体、字重、`MacFontSlant`、`MacTextDecorations`、颜色与自定义内联样式；
  - `MacRichTextBlock` 内置跨片段文本选择、剪贴板复制以及可点击超链接（Links）悬停反馈与激活回调；
- **GFM Markdown 删除线与任务列表扩展**：
  - 扩展内置 Markdown 渲染与解析能力，原生支持 GitHub Flavored Markdown（GFM）`~~删除线~~` 语法及 `- [ ]` / `- [x]` 任务列表（Task Lists）；
- **全文本编辑器字素簇与按词光标导航（Grapheme & Word-Wise Caret Navigation）**：
  - 全面升级单行与多行文本编辑控件，统一支持按字素簇（Grapheme Cluster）精确移动、退格与删除以及按词（Word-Wise）快捷键跳转与选区扩展，彻底消除多码点 Emoji、组合音符与多语种混合文本的编辑错位。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本、`package.json` 版本与官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）的 `MacUI.Sharp.Desktop` 包引用更新至 `0.6.0-rc.1`。

---

## [V0.5-RC4] (0.5.0-rc.4) — 2026-12-15

**MacUI.Sharp** V0.5 系列最终冻结候选版（对应 NuGet 包版本 `0.5.0-rc.4` / Series 0.5 Freeze — Real NativeAOT & Trimming CI Gates, Unified `MacUI.Sharp.Desktop` Onboarding, Interop Hardening & Docs Refresh）：面向 Windows（Win32）与 Linux（X11 / 原生 Wayland）补齐真实的 `PublishAot=true` 与 `PublishTrimmed=true` 原生发布冒烟工程和双平台 CI 门禁，将官方 `dotnet new` 项目模板与 Studio Demo 全面升级为一键安装 `MacUI.Sharp.Desktop` 与 `MacDesktopApp.Create()` 启动入口，深度加固 Win32 与 Linux 原生后端的 NativeAOT 互操作兼容性，升级 Windows Demo 为无控制台黑框 `WinExe` 启动并新增 `--wayland` 命令行体验参数，修复 Demo 演示包重复打包 `NUGET_README.md` 的问题，并完成全站中英文文档刷新与 VitePress 死链保护门禁。

### 真实 NativeAOT 与裁剪端到端验证及 CI 门禁（Real NativeAOT / Trimming Smoke & CI Gates）
- **真实 `PublishAot=true` 与 `PublishTrimmed=true` 冒烟验证项目**：
  - 新增专用 NativeAOT 与全量裁剪冒烟验证工程，覆盖 `MacUI.Sharp` 核心布局与控件树、Skia 渲染API 以及 `MacUI.Sharp.Desktop` 平台引导链路的真实原生二进制发布与运行验证，使 NativeAOT 与裁剪兼容从静态分析跃升为可重复执行的真实产物验证；
- **Windows / Linux 双平台 CI 门禁接入**：
  - 在 GitHub Actions Windows 与 Linux 流水线中接入真实 `PublishAot=true` 与 `PublishTrimmed=true` 发布及执行门禁，持续拦截反射、动态代码生成、不安全封送与裁剪告警回归。

### Win32 与 Linux 平台后端 NativeAOT 互操作加固（Win32 & Linux NativeAOT Interop Hardening）
- **Windows（Win32）与 Linux（X11 / 原生 Wayland）原生互操作硬化**：
  - 全面审计并加固 `MacUI.Sharp.Win32` 与 `MacUI.Sharp.Linux` 中的底层 P/Invoke、结构体封送、函数指针/回调生命周期及 COM / X11 / 原生 Wayland 互操作路径，在 `.NET 8`–`.NET 11` 严格满足 `IsAotCompatible` 与 `IsTrimmable` 零警告原生发布要求，同时完整保持 `.NET Framework 4.8`（`net48`）兼容。

### 一键桌面聚合包体验、模板、Demo 与打包修复（`MacUI.Sharp.Desktop`, Templates, Demo & Packaging）
- **官方模板与 Studio Demo 全面升级至 `MacUI.Sharp.Desktop` + `MacDesktopApp.Create()`**：
  - 官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）及 Studio Demo 全面采用一键安装聚合包 `MacUI.Sharp.Desktop` 与统一的 `MacDesktopApp.Create()` 启动入口，消除多包引用与重复平台引导样板代码；
- **Demo `WinExe` 零控制台启动与 `--wayland` 命令行参数**：
  - 将 Windows 端 `MacUI.Sharp.Demo` 升级为 `WinExe` 桌面子系统输出，双击直接以纯净原生桌面窗体启动而不再闪现黑色控制台窗口，同时保留 `--help` 与离屏 `--screenshot` 等 CLI 参数能力；
  - 为 Studio Demo 新增 `--wayland` 命令行选项，方便在 Linux Wayland 桌面会话中显式切换并验证原生 Wayland 后端与 Skia 渲染API 表现；
- **修复 Demo 演示包重复打包 `NUGET_README.md`**：
  - 修复 `samples/MacUI.Sharp.Demo.Package/MacUI.Sharp.Demo.Package.csproj` 继承根级 `Directory.Build.props` 时同时打入 `NUGET_README.md` 与 `DEMO_PACKAGE_README.md` 的问题，确保各 .NET 版本 Demo NuGet 包仅打包专属 `DEMO_PACKAGE_README.md`。

### 全站文档刷新与 VitePress 死链门禁（Documentation Refresh & VitePress Dead-Link Guard）
- **双语文档全量同步**：
  - 围绕 V0.5 冻结 API 全面刷新仓库说明、NuGet 展示文档及 VitePress 文档站点，统一呈现 `MacUI.Sharp.Desktop` 一键安装、`MacDesktopApp.Create()` 起步方式、Skia 渲染API、Windows（Win32）与 Linux（X11 / 原生 Wayland）双平台特性及 NativeAOT / 裁剪发布说明；
- **VitePress 死链保护门禁**：
  - 强化文档构建流水线的 VitePress 死链检测门禁，杜绝失效相对路径、缺失页面与过期锚点进入发布站点。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容；同步将根级包版本与官方 `dotnet new` 项目模板包引用更新至 `0.5.0-rc.4`。

---

## [V0.5-RC3] (0.5.0-rc.3) — 2026-12-15

**MacUI.Sharp** V0.5 架构深度治理、渲染API 质量与多屏稳定性候选版（对应 NuGet 包版本 `0.5.0-rc.3` / Architecture, Rendering API, Layout, Lifecycle, Threading & Win32 Multi-Monitor Release）：全面统一全部 26 个容器的坐标变换与命中测试体系，将 `MacScrollViewer` 升级为零重排画布平移顺滑滚动与离屏脏矩形裁剪，根治 `MacWindowRoot` 视觉树卸载泄漏并提升 `FeedbackOverlay` 至顶层，修复 Skia 渲染API 背景模糊局部重绘/软件玻璃渐变/HiDPI 颗粒纹理/SaveLayer LCD 次像素缺陷，并强化 `MacConfig` 线程安全、MVVM 跨线程绑定调度、Win32 多显示器最大化与独立浮层 DPI/TopMost 表现以及无障碍与本地化细节。

### 架构与布局引擎修复（Core Architecture, Coordinate Transforms & Scrolling）
- **统一 26 个容器的坐标变换与命中测试（`RenderTransform` / `MacViewbox` / `MacScrollViewer` / `HitTestCore`）**：
  - 统一 `MacElement` 视觉树中 `RenderTransform`、`MacViewbox` 缩放变换与 `MacScrollViewer` 滚动偏移的全局/局部坐标换算链路，并在全部 **26 个容器控件**中对齐 `HitTestCore` 与指针/脏区/焦点边界映射，彻底消除嵌套缩放、平移、旋转或滚动后点击偏移、悬停错位与浮层锚点漂移；
- **零重排画布平移顺滑滚动与离屏脏矩形裁剪（`MacScrollViewer`）**：
  - 重构 `MacScrollViewer` 滚动路径为基于画布平移（Canvas Translation）的零重排（Zero-Arrange）顺滑滚动，滚动过程中不再触发整棵子树重复布局测量与排列；
  - 同步接入视口外离屏裁剪与局部脏矩形（Dirty-Rect）精确映射，滚动容器内的脏区自动按视口边界裁切并在完全滚出屏幕时跳过无效重绘，显著降低长列表与复杂表单的滚动 CPU/GPU 开销；
- **视觉树生命周期防泄漏与顶层反馈浮层（`MacWindowRoot` / `FeedbackOverlay`）**：
  - 修复 `MacWindowRoot` 在动态替换内容、关闭窗口或移除子树时可能遗留子元素未收到 `DetachedFromVisualTree` 通知及事件/焦点/动画回调引用泄漏的问题；
  - 将 `FeedbackOverlay`（全局 Toast / 通知 / 反馈层）统一提升至 `MacWindowRoot` 顶层渲染与命中管理，确保在模态遮罩、滚动视图与页面切换过渡之上始终稳定可见且不破坏下层布局。

### Skia 渲染API 修复与画质提升（Skia Rendering API）
- **背景模糊局部重绘接缝修复（Backdrop Blur Partial Repaint）**：
  - 修复开启局部脏矩形重绘时 `Backdrop` 实时毛玻璃采样未按模糊半径（Blur Radius）向外扩张脏区边界导致的边缘撕裂、暗边与残留接缝问题，确保局部重绘像素与全量重绘完全一致；
- **软件渲染玻璃渐变与 HiDPI 颗粒纹理校准**：
  - 修复 CPU 软件渲染模式下液态玻璃（Liquid Glass）表面的渐变压制与高光过渡断层问题，恢复平滑自然的半透明层次；
  - 修复高 DPI（HiDPI / Retina）缩放下毛玻璃平铺颗粒纹理（Grain）随逻辑/物理像素比例失真或过粗的问题，确保 100%–250% 缩放均呈现细腻统一的磨砂质感；
- **`SaveLayer` 离屏层 LCD 次像素抗锯齿修复**：
  - 修复在透明离屏 `SaveLayer`（如半透明卡片、淡入淡出与毛玻璃层）中残留 LCD ClearType 次像素混合导致文字彩边或发虚的渲染API 缺陷，自动在离屏透明合成期间安全切换灰度抗锯齿。

### 线程安全、MVVM、Win32 多屏与无障碍本地化（Threading, MVVM, Win32 & Accessibility）
- **线程安全 `MacConfig` 与 MVVM 跨线程绑定调度**：
  - 加固 `MacConfig` 全局配置项的并发读写与通知订阅线程安全性，消除后台任务与 UI 线程并发读取/修改主题、性能或缩放配置时的竞态风险；
  - 完善 MVVM 数据绑定与 `INotifyPropertyChanged` / 命令状态刷新在非 UI 线程触发时的自动 UI 线程调度（Dispatch），防止后台异步结果回写引发视觉树跨线程访问异常；
- **Windows（Win32）多显示器最大化与独立 OS 浮层弹窗修复**：
  - 修复多显示器（含不同 DPI 与非原点副屏）环境下无边框及自定义标题栏窗口最大化时的工作区边界计算与任务栏避让缺陷，杜绝副屏溢出或留白；
  - 修复独立 OS 顶层浮层弹窗（`Win32OsPopupWindow`）在跨屏/混合 DPI 显示器定位偏移以及 `TopMost` 置顶层级同步异常的问题；
- **无障碍（Accessibility）与本地化（Localization）修复**：
  - 修复无障碍语义树在控件状态变更、动态移除与弹窗聚焦期间的节点属性与朗读名称同步问题，并补齐控件默认文案与多语言切换时的本地化一致性。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容，同步更新官方 `dotnet new` 项目模板（`macui-app` / `macui-mvvm`）包引用至 `0.5.0-rc.3`。

---

## [V0.5-RC2] (0.5.0-rc.2) — 2026-12-15

**MacUI.Sharp** V0.5 稳定化与全链路 P0 缺陷清零候选版（对应 NuGet 包版本 `0.5.0-rc.2` / Post-V0.5-RC P0 Stability, Rendering API & Packaging Release）：聚焦核心布局/动画/控件健壮性、Skia 渲染API 资源安全、Windows（Win32）与 Linux（X11 / 原生 Wayland）平台后端加固、`MacUI.Sharp.Desktop` 传递性打包与 NativeAOT 静态裁剪、`.NET Framework 4.8` 约 **201.5 MB** 无效跨平台原生依赖精简、Demo 交互生命周期修复，以及 `release.yml` 预发布标签 SemVer 2.0 归一化。

### 问题修复与稳定性加固（P0 Fixes & Hardening）
- **核心引擎（Core — 布局 / 动画 / 主题 / 图元）**：
  - 加固 `MacGrid`、`MacWrapPanel` 在极端约束与动态子节点增删场景下的测量/排列边界处理，防止 NaN / 无穷大尺寸传播；
  - 修复 `AnimationClock` 与 `EasingCurves` 在异常时间步长与边界参数下的计算稳定性问题，并加固 `MacTheme` 与 `MacImagePrimitives` 的状态与图像元数据校验。
- **内置控件与交互（Controls）**：
  - 修复 `MacTransitionContentControl` 与 `MacTabView` 在高频连续切换或卸载时的过渡状态清理与视觉树一致性问题；
  - 修复 `MacImage` 与 `MacSvgDocument` 的图像/矢量解析与渲染边界隐患，以及 `MacScrollBar` 与 `MacContextMenu` 的交互命中与状态恢复细节。
- **Skia 渲染API 与资源缓存（Skia Rendering API）**：
  - 加固 `SkiaSurfaceHost`、`SkiaResourceCaches`、`SkiaTypefaceCache`、`SkiaAnimatedImageDecoder` 与 `SkiaSnapshotExporter` 在离屏渲染API 切换、并发缓存回收、字体回退与动图帧解码中的生命周期与原生内存安全。
- **Windows（Win32）原生平台后端**：
  - 修复 `Win32PlatformHost`、`Win32Native`、`Win32OsPopupWindow` 与 `Win32TrayIcon` 在事件循环退出、原生互操作签名、跨出窗口边界的独立 OS 浮层定位/关闭及系统托盘生命周期中的 P0 稳定性问题。
- **Linux（X11 与原生 Wayland）原生平台后端**：
  - 加固 `LinuxPlatformHost`、`X11Window`、`X11OsPopupWindow`、`X11Clipboard`、`X11ScreenProvider` 与 `WaylandNative` 的底层协议互操作、多显示器几何查询、富格式剪贴板读写、独立 OS 顶层浮层弹窗及原生 Wayland 交互稳定性；同步更新 `MacUI.Sharp.Linux` NuGet 描述以完整体现 X11 与原生 Wayland 能力。
- **`MacUI.Sharp.Desktop` 打包、NativeAOT 裁剪与 `.NET Framework 4.8` 201.5 MB 体积精简**：
  - 修复 `MacUI.Sharp.Desktop.csproj` 依赖传递：为全部 4 个核心与平台子项目引用设置 `PrivateAssets="none"`，确保 `buildTransitive` 规则完整传递至使用一键聚合包的应用项目；
  - 优化 `MacDesktopApp` 与 `UseDesktopPlatform()`：在 `.NET 8+` 改用直接 `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()` 分支与 `[MethodImpl(MethodImplOptions.NoInlining)]`，使 ILLink / NativeAOT 可在编译期常量折叠并完整裁剪未使用的另一操作系统平台后端程序集；
  - **`.NET Framework 4.8` 瘦身 ~201.5 MB**：`MacUI.Sharp.Skia.csproj` 在 `net48` 目标上条件排除 `SkiaSharp.NativeAssets.Linux` 与 `HarfBuzzSharp.NativeAssets.Linux`，并新增 `buildTransitive/net48/MacUI.Sharp.Skia.props` 默认剔除不可用的 macOS `.dylib` 二进制，消除 Windows `.NET Framework 4.8` 构建与发布输出中约 **201.5 MB** 的无效跨平台原生文件；
  - 全库项目统一采用 `[MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net8.0')` 精确判定 `IsTrimmable` 与 `IsAotCompatible`（严格保持 `net48;net8.0;net9.0;net10.0;net11.0` 五框架支持）。
- **Demo 交互生命周期与启动顺序修复**：
  - 修复 `samples/MacUI.Sharp.Demo/Program.cs` 与 `ProStudioPage.cs` 使用 `--page prostudio` 直接启动时的窗口挂载顺序问题：在绑定 `MacDispatcher` / `MacWindowManager` 并调用 `root.AttachPlatformWindow(window)` 后立即同步 `ProStudioPage` 的多显示器拓扑与高级窗口控制卡片，确保首帧即显示真实的「原生连接 / Live OS」与「当前窗口 / Current」显示器状态，不再错误停留于「离屏模式 / Headless」；
  - 修复 `ProStudioPage.BuildV05FormAndAsyncCommandCard` 异步提交生命周期泄漏：通过 `CancellationTokenSource` 协作取消与代际校验挂接 `DetachedFromVisualTree` / `AttachedToVisualTree`，切换页面或切换语言时立即取消进行中的异步提交，杜绝修改已卸载控件或触发过期 Toast，切回页面后自动恢复干净可提交状态。
- **发布流水线 SemVer 2.0 标签归一化（`.github/workflows/release.yml`）**：
  - 扩展 `prepare` 作业的预发布标签规范化逻辑：在原有 `rc` / `rc(\d+)` 基础上补充 `beta` → `beta.1`、`beta(\d+)` → `beta.$1`、`alpha` → `alpha.1`、`alpha(\d+)` → `alpha.$1`，确保 `V0.5-RC2`、`V0.6-RC1`、`V1.0-BETA`、`V1.0-BETA2`、`V1.0-ALPHA` 等标签均稳定映射为规范 SemVer 2.0 预发布版本号（`0.5.0-rc.2`、`0.6.0-rc.1`、`1.0.0-beta.1`、`1.0.0-beta.2`、`1.0.0-alpha.1`）。

### 测试与构建规范（Verification）
- 面向全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）保持 `TreatWarningsAsErrors=true`、`Nullable=enable` 及 `.NET 8`–`.NET 11` `IsTrimmable` / `IsAotCompatible` 零警告兼容，覆盖 Windows（Win32）与 Linux（X11 / 原生 Wayland）双平台全量回归验证与 6 包 NuGet 发布流程。

---

## [V0.5-RC] - 2026-12-14

**MacUI.Sharp** 桌面生态与核心架构大版本升级（对应 NuGet 包版本 `0.5.0-rc.1`）：全新推出一键安装聚合包 **`MacUI.Sharp.Desktop`** 与 **342 个内置苹果风格矢量图标**，全面补齐应用内与操作系统双向拖拽、富格式剪贴板、高级窗口控制与多屏/独立 OS 浮层弹窗、视觉树生命周期与 2D 变换、完整 `ICommand` / `INotifyDataErrorInfo` / `MacForm` 校验体系，并实现 Linux 真实原生 Wayland 交互协议、系统托盘与 XDG Desktop Portal 文件框，同时清零新一轮跨平台 P0 / P1 / P2 缺陷。

### 新增功能（Features）
- **一键桌面聚合包与现代分发就绪（`MacUI.Sharp.Desktop` / NativeAOT / Trimming / SourceLink）**：
  - 全新发布单包一键安装的 **`MacUI.Sharp.Desktop`** 聚合包（Metapackage），自动聚合 `MacUI.Sharp`、`MacUI.Sharp.Skia`、`MacUI.Sharp.Win32` 与 `MacUI.Sharp.Linux`，一条 `dotnet add package MacUI.Sharp.Desktop` 即可快速起步 Windows 与 Linux 桌面应用；
  - 在 `.NET 8`–`.NET 11` 目标框架全面启用 `IsAotCompatible`、`IsTrimmable` 与 SourceLink 源码符号调试支持，同时完整保留 `.NET Framework 4.8` 兼容（严格保持 5 个目标框架：`net48;net8.0;net9.0;net10.0;net11.0`）。
- **342 个内置苹果风格矢量图标（`MacIconGlyph` & `MacIconCatalog`）**：
  - 内置覆盖导航、文档、编辑、媒体、通讯、开发工具、系统状态与硬件设备的 **342 个**苹果风格矢量图标枚举（`MacIconGlyph`）；
  - 配套可按名称、分类与关键词实时检索的 **`MacIconCatalog`**，支持任意 DPI 无损矢量绘制与主题色自动适配。
- **应用内拖拽引擎、富格式剪贴板与 OS 双向拖拽**：
  - 新增应用内拖拽引擎 **`MacDragDropManager`**，支持跨控件拖拽数据负载、目标悬停反馈与放置效果协商；
  - 新增富格式剪贴板能力 **`IRichClipboard`**，在纯文本之外原生支持图片、HTML 片段与文件列表的跨应用读写；
  - 升级操作系统级双向拖拽：Windows 端实现 NativeAOT 兼容的 OLE `IDropTarget` / `DoDragDrop` 拖入与拖出（同步保持 `WM_DROPFILES` 兼容），Linux 端实现实时 X11 `Xdnd` 拖入与拖出交互。
- **完整窗口控制、多屏枚举与独立 OS 顶层浮层弹窗**：
  - 新增 **`IAdvancedWindowCapability`** 窗口高级控制接口，统一提供窗口位置读写、无边框真全屏、置顶（Topmost）、窗体整体透明度（Opacity）、点击穿透（Click-through）及最小/最大尺寸约束；
  - 新增 **`MacScreen`** 多显示器枚举 API，可查询所有连接显示器的物理像素边界、工作区矩形、DPI 缩放比与刷新率；
  - 新增跨窗体独立操作系统顶层浮层弹窗能力 **`IOsPopupWindow`**，使下拉菜单、弹出面板与悬浮提示可自然跨越主窗口边界显示，避免被小窗裁切。
- **核心架构、交互与 MVVM 表单校验升级**：
  - **视觉树生命周期**：`MacElement` 新增 `AttachedToVisualTree` 与 `DetachedFromVisualTree` 生命周期回调与事件，便于按挂载周期自动初始化和清理订阅/原生资源；
  - **对齐、`ZIndex` 与 2D `RenderTransform`**：补齐控件级对齐与 `ZIndex` 渲染/命中层级排序，新增 2D `RenderTransform`（支持平移、缩放、旋转绘制及自动逆变换精确命中测试）；
  - **键盘隧道冒泡与焦点闭环**：引入键盘事件隧道与冒泡路由（`OnPreviewKeyDown` → `OnKeyDown`）、Popup 模态焦点闭环及关闭后原焦点自动恢复，并新增 **`MacScrollViewer.ScrollIntoView`** 自动滚入可视区；
  - **完整 MVVM 命令与表单校验**：全交互控件接入 `ICommand` 绑定，新增防重入异步命令 **`MacAsyncRelayCommand`**、集中管理订阅释放的 **`MacBindingScope`**，以及基于 **`INotifyDataErrorInfo`** 的实时验证体系与 **`MacForm`** 表单校验组件。
- **Linux 原生生态大幅跃升**：
  - **真实原生 Wayland 交互协议**：`WaylandWindow` 完整接入 `wl_compositor`、`xdg_toplevel`、`wl_shm`、`wl_egl_window` 与 `wl_seat` 指针/键盘协议，在现代 Wayland 桌面会话中提供真实可交互渲染API与窗口体验；
  - **真实 Linux 系统托盘**：`LinuxTrayIcon` 支持 X11 XEmbed 系统托盘图标与交互，并新增 StatusNotifierItem（SNI）桌面托盘服务探测；
  - **XDG Desktop Portal 原生文件框**：`LinuxFileDialogProvider` 优先调用现代 Linux 桌面的 XDG Desktop Portal 原生文件选择器（兼容沙箱环境与桌面原生主题），不可用时自动优雅回退至 `zenity` / `kdialog`。

### 问题修复（Fixes）
- **Windows（Win32）后端修复**：
  - 修复 Win32 文件夹选择框在 MTA 线程调用 COM `IFileOpenDialog` 触发的死锁问题（自动封送至专用 STA 线程执行），并为 Demo 入口补齐 `[STAThread]`；
  - 修复 `Win32TrayIcon` 加载自定义图标时因像素预乘/掩码位图处理不当导致的空白或花屏问题；
  - 修复 Windows 同窗口切换或移动光标时输入法候选窗未实时刷新的问题（同时严格保留 `Win32Window.ApplyWin32ImePosition` 重入锁并继续在 `WM_IME_NOTIFY` 中过滤 `IMN_SETCOMPOSITIONWINDOW` / `IMN_SETCANDIDATEPOS`）；
  - 修复 `Win32PlatformHost.RequestExit` 可能遗留多余 `WM_QUIT` 消息干扰后续事件循环的问题。
- **Linux（X11 / Wayland）后端与打包修复**：
  - 修复 Linux X11 过渡动画快照因 Alpha 通道未正确填充导致约 99% 区域透明空白的问题；
  - 修复 Linux X11 窗口最大化过程中事件队列被高频状态通知冲刷导致状态同步异常的问题；
  - 修复 `X11GlxEglPresenter` 与 `X11PresenterFactory` 的驱动探测、上下文切换与资源释放安全隐患；
  - 修复 Linux 环境下打包 `MacUI.Sharp.Win32` 时触发 `NU5129` 路径警告的问题，并在 CI 与 Release 全部 `dotnet pack` 步骤强制启用 `-p:TreatWarningsAsErrors=true`。
- **核心控件、输入、排版与主题修复**：
  - 为 14 个支持指针按压/拖拽捕获的控件全面补齐 **`OnPointerCaptureLost`** 恢复处理，彻底消除窗口失焦或弹窗打断后控件卡死在拖拽/按压态的问题；
  - 修复 `MacNativeControlHost` 在切换页面、父容器隐藏或滚动出视口后原生子窗口仍悬空停留的问题，自动隐藏并同步裁剪；
  - 修复 8 个滚动控件到达边界时滚轮事件穿透或未正确向上冒泡的问题；
  - 修复混合 Popup（窗内浮层与独立 OS 顶层浮层并存）的层级、外部点击关闭与焦点同步问题；
  - 修复 `MacTextArea` 软换行未使用真实字体宽度测量且在折行/编辑处拆断 UTF-16 代理对的问题；
  - 修复 HarfBuzz 排版对组合音符（Combining Marks）字距的错误累加，以及开启 `FollowSystemTheme` 时启动首帧未即时同步当前系统浅色/深色外观的问题。

### 测试与验证
- **CI / Release / 文档流水线加固**：CI 与 Release 工作流将 `MacUI.Sharp.Desktop` 纳入全平台打包与 NuGet 发布列表，所有 `dotnet pack` 强制 `-p:TreatWarningsAsErrors=true`；文档工作流新增 `pull_request` 自动构建校验防止坏链与 npm 依赖升级破坏站点；Dependabot 将 `SkiaSharp*` 与 `HarfBuzzSharp*` 合并为 `skiasharp-family` 同步更新组避免托管与原生包版本漂移；
- **全目标框架验证**：覆盖 `.NET Framework 4.8` 及 `.NET 8 / 9 / 10 / 11` 全部 5 个目标框架的 Release 零警告编译（含全 5 库 NativeAOT / 裁剪静态分析）、全量 xUnit v3 单元测试共 **2,825 / 2,825 项 100% 通过**（每框架 565 项，涵盖 V0.5-RC 全部新特性与 P0/P1/P2 回归用例）、全部 6 个 NuGet 包零警告打包、Windows/Linux 模板端到端校验与双平台 Demo 离屏渲染验证。

---

## [V0.4-RC] - 2026-12-14

**MacUI.Sharp** 全链路稳定性、渲染清晰度与跨平台细节深度修复版（对应 NuGet 包版本 `0.4.0-rc.1`），全面清零全仓审计发现的 **P0 / P1 / P2** 缺陷，大幅提升多窗口、多显示器、高刷屏、中文排版与 Linux 桌面体验，并新增 Linux x64 演示程序自动发布。

### 问题修复（Fixes）
- **核心框架与交互**：
  - 修复 `MacWindowRoot.HandleKeyDown` 提前拦截 `Tab` 键导致 `MacTextArea`、`MacCodeEditor`、`MacDataGrid` 与 `MacKeyRecorder` 无法响应 Tab 缩进/切换单元格的问题；
  - 修复禁用父容器（`IsEnabled = false`）不拦截子控件鼠标/滚轮/光标事件且不统一变灰的问题（新增 `MacElement.IsEffectivelyEnabled` 并在 `EffectiveOpacity` 中单次应用禁用透明度）；
  - 修复 `MacDataGrid` 按 `F2` 无法进入内联编辑的问题（由 Win32 原始键码 `0x71` 修正为跨平台枚举 `MacKey.F2`）；
  - 修复隐藏/移除控件后焦点残留与 Alt+Tab 丢失捕获导致滑块/滚动条卡死拖拽态的问题（新增 `FocusManager.ValidateFocus`、`PointerRouter.CancelCapture` 与 `IPointerCaptureLossCapability`）；
  - 修复弹窗（`MacPopupLayer`）、模态层（`MacSheet` / `MacAlertDialog`）与自定义标题栏的命中冲突，杜绝孤儿弹窗与误拖窗口；
  - 修复 `MacAlertDialog` / `MacSheet` 通过 `Escape` 或点击遮罩关闭时遗漏 `Dismissed` / `onCancel` 回调的问题，并补齐 `MacAlertDialog` 回车确认默认按钮；
  - 修复打开子窗口重置全局帧率/性能策略以及关闭窗口未自动解绑 `MacWindowRoot` 15+ 事件句柄泄漏的问题（新增 `DetachPlatformWindow()` 并在 `MacWindowManager.Open` 中优先注册窗口）；
  - 修复 `MacUiSynchronizationContext.Send` 在宿主退出后永久死锁及防抖定时器未捕获异常风险；
  - 修复 Windows 输入法预编辑文字在 7 个编辑控件（`MacCommandPalette`、`MacDataGrid`、`MacAutoCompleteBox`、`MacEditableComboBox`、`MacTagInput`、`MacPropertyGrid`、`MacNumericUpDown`）中不可见的问题（新增 `IImeCompositionCapability` 按控件能力动态切换内联/系统组合框）；
  - 修复 5 个文本编辑控件删除/移动越过 Emoji 与扩展汉字时拆断 UTF-16 代理对的问题；修复嵌套滚动容器到顶/底后吞掉滚轮事件、`ArrangeOverride` 引起多余布局重排、忽略 `ReduceMotion` 及 MVVM 双向绑定值修正不同步问题。
- **Skia 渲染API与字体引擎**：
  - 修复 `SkiaTypefaceCache` 将 Emoji（`>= U+2E80`）误判为 CJK 导致中文主字体缓存被 `Segoe UI Emoji` 永久污染的严重缺陷，并为字符回退缓存增加 LRU 上限与原生 `SKTypeface` 实例去重池；
  - 修复 `SkiaSurfaceHost` 持久 GPU 离屏层无条件使用 `SKPixelGeometry.Unknown` 导致普通不透明 GPU 窗口 ClearType 亚像素抗锯齿被静默关闭的问题（现仅在 Mica/Acrylic/透明窗体禁用 LCD 亚像素，不透明 GPU 窗口恢复原生 ClearType 锐利文字）；
  - 修复 `SkiaSurfaceHost.Resize` 失败遗留已释放 `SKSurface` 与直接调用原生 `glViewport` 破坏 Skia 状态缓存的问题，新增 `AbandonGpuContext()` 与原子替换；
  - 修复非零字距（`LetterSpacing != 0`）强制关闭 HarfBuzz 塑形及 `SkiaTextMeasurer.HitTestCaretIndex` 忽略 HarfBuzz/RTL 簇映射的问题；
  - 为 `SkiaBlurFilterCache` 与 `SkiaImageCache` 非租约兼容接口增加延迟回收保护，避免并发 LRU 淘汰引发释放后使用（UAF）。
- **Windows（Win32）后端**：
  - 修复 `SetWindowIcon` 绘制到 `Unpremul` 画布并传入未初始化掩码内存导致窗口/任务栏图标空白或花屏的问题；
  - 修复多窗口关闭时 GPU Presenter 释放晚于 `DestroyWindow` 且未校验 `MakeCurrent` 返回值可能串扰其他窗口 GL 上下文的问题；
  - 修复 `Win32SoftwarePresenter.Resize` 异常路径先释放 DIB 再释放 `SKSurface` 的 UAF 问题；
  - 修复 `Win32TrayIcon` 跨线程 `Dispose` 引发 `CallbackOnCollectedDelegate` 崩溃，以及 `HWND_MESSAGE` 在 `explorer.exe` 重启后托盘图标永久消失的问题（改用隐藏 `WS_POPUP` 并监听 `TaskbarCreated`）；
  - 修复多显示器副屏最大化溢出、自动隐藏任务栏被挡住（增加 2px 边缘留隙）、子窗口未按父窗所在屏居中、`WM_DPICHANGED` 重复触发 `Resized` 与刷新率锁定主屏的问题；
  - 修复 `Win32Clipboard` 偶发锁定后永久停留在内存回退态、`Win32PlatformHost.RequestExit()` 跨线程不安全、`Win32SystemThemeProvider` 持锁 `Join` 与关闭活跃句柄、以及 GPU Presenter 缺少 `EGL_CONTEXT_LOST` 恢复与运行时 `SetBackdrop` 动态切换 DirectComposition 的问题；
  - 修复 `.NET Framework 4.8` 的 `MacUI.Sharp.Win32.targets` 仅挂在 `AfterBuild` 导致 `dotnet publish` 丢失 `x64\av_libglesv2.dll` 的问题。
- **Linux（X11 / Wayland）后端**：
  - 修复 `X11GlxEglPresenter` 关闭任意子窗口直接调用 `eglTerminate` 破坏进程内其余所有窗口的问题（改为按 `Display*` 引用计数共享 `EGLDisplay`），并补齐 `EGL_NATIVE_VISUAL_ID` 匹配与 UI 线程亲和；
  - 修复 `X11SoftwarePresenter.Resize` 放大窗口时先释放旧像素缓冲再重绑 `SKSurface` 的堆 UAF 问题；
  - 修复缺少 `XSetErrorHandler` 导致瞬态 X11 协议错误直接 `exit(1)` 杀掉进程的问题；
  - 修复 `LinuxFileDialogProvider` 传入 Zenity 4.0+ 已移除参数 `--confirm-overwrite` 导致现代发行版保存对话框静默取消的问题，并修复 `ReadToEnd()` 阻塞超时与补齐 `--attach`；
  - 修复 `WaylandWindow` 未绑定交互表面却误报 `WaylandEgl` 及无 `DISPLAY` 时静默启动无头窗口的问题；
  - 修复 `X11Window` 中文窗口标题乱码（补齐 `_NET_WM_NAME` UTF-8）、`_NET_WM_STATE` 状态不同步、标题栏双击最大化被拖拽截断、长按按键发多余 `KeyUp`、多屏居中/最大化跨双屏中缝与 `Expose` 软件重绘残影；
  - 修复 `X11GenieAnimator` 无合成器时闪黑框（检测 `_NET_WM_CM_S{n}`）、缺点击穿透（`ShapeInput`）与首帧黑闪；
  - 修复 `X11Clipboard` 误吞 Xdnd 事件、不支持大文本 `INCR` 与吐出旧文本缓存，以及 `LinuxTrayIcon` 虚报 `IsSupported = true` 的问题。
- **Demo 与项目模板**：
  - 修复 Demo 顶部 `Ctrl+K` 快捷搜索未注册、`Reset` 重置按钮覆写 `MacTextRenderingMode.Auto` 并连发多条提示、`Program.cs` 传入 `feedbackHost: null` 导致静态 `MacMessage.*` 失效、`StatusChip` 中文裁切与最小化时长滑块下限不一致问题；
  - 修复 `dotnet new` 模板 `.csproj` 版本号硬编码（打包时自动注入 `$(PackageVersion)`）与 `macui-mvvm` 子窗口关闭计数不归零、切语言不刷新初始标题与偏好设置深色开关缺反向绑定问题。

### 新增与优化（Updates）
- **Windows 原生体验增强**：窗口最大化/还原动画由 `SW_HIDE` 升级为 `DWMWA_CLOAK` 彻底消除任务栏闪烁与焦点丢失，且过渡期间不再冻结同进程其他窗口；文件夹选择框升级为 Vista+ COM `IFileOpenDialog`（`FOS_PICKFOLDERS`，支持长路径与非 `[STAThread]` 线程）；UI Automation 补齐 `Invoke`/`Toggle`/`Value`/`RangeValue` 控制模式与 `UiaDisconnectProvider` 安全断开。
- **Linux 底层与渲染增强**：`LinuxPlatformHost` 引入统一非阻塞 `pipe` 唤醒 `poll([displayFd, wakeFd])` 消除延迟与双倍等待；`LinuxSystemThemeProvider` 升级为进程级共享轮询并切回 UI 线程通知；`X11Native.XVisualInfo` 修正 32 位 ABI 布局并支持 `NativeLibrary` / `libc` 动态加载；`SkiaShadowBitmapCache` 支持 HiDPI 分辨率自适应，神奇效果渲染器引入线程本地缓冲池消除高帧率每帧 GC 分配并修复 `GlassBlur` 透明度叠乘跳变。
- **CI / Release 全平台发布升级**：新增 `ubuntu-latest` 发布流水线，发版前强制通过 Linux 全量单元测试与模板端到端校验，并自动附带 **`MacUI.Sharp.Demo-linux-x64-net8.0..net11.0.tar.gz`** 演示包；Demo 冒烟升级为离屏 `--screenshot` PNG 校验，消除 GitHub Actions Node 20 弃用警告，并全面硬化性能基准测试防共享 CI 虚拟机抖动。

### 测试与验证
- 新增 `V04AuditRegressionTests` 12 组全链路回归测试，覆盖全部 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`），共 **2,695 / 2,695 项测试 100% 通过**，0 警告 0 错误；
- 本地实测通过 `MacUI.Sharp.Templates` 动态版本注入、`net48` 模板构建与 `dotnet publish` 携带 `x64\av_libglesv2.dll`，以及 `net48` / `net10.0` Demo 2560×1640 Retina 离屏渲染验证。

---

## [V0.3-RC4] - 2026-12-14

**MacUI.Sharp** 窗口最小化/还原坐标精准对齐修复与多 .NET 版本演示包发布版（对应 NuGet 包版本 `0.3.0-rc.4`），彻底修复神奇效果及全部最小化动画偏离应用程序位置/落向屏幕正中心的问题，并正式在 GitHub Packages 与 GitHub Releases 上线 `.NET Framework 4.8` 及 `.NET 8`–`.NET 11` 全部 5 个版本的开箱即用演示程序。

### 问题修复
- **彻底修复窗口最小化与还原动画（神奇效果 Genie、Scale、FadeSlide、Suck、FlipCollapse）坐标偏移与落向屏幕正中心问题**：
  - **Windows 10/11 真实任务栏应用图标定位（`Win32TaskbarButtonLocator` / `Win32TaskbarButtonMatcher`）**：此前 `QueryTaskbarEdgeAndTarget` 直接取窗口水平中心投影到任务栏（窗口居中或最大化时即为屏幕正中心），现新增零外部依赖的 COM `IUIAutomation` 单次缓存查询（~2–5 ms），按当前窗口标题（兼容中英文「- 1 个运行窗口」/「- 1 running window」及多窗口未合并场景）与进程 `AutomationId` 精准定位主/副显示器任务栏上的本应用图标矩形，屏蔽开始/搜索/托盘等系统按钮；在第三方 Dock 或点击任务栏图标场景自动回退至任务栏实时鼠标锚点与最小化前缓存坐标；
  - **窗口可见起点坐标 1:1 像素对齐（`Win32Native.TryGetVisibleWindowScreenRect`）**：无边框自定义标题栏窗体改用 `ClientToScreen(0, 0) + GetClientRect`，标准边框窗体优先采用 `DWMWA_EXTENDED_FRAME_BOUNDS`，彻底消除最大化状态下 `GetWindowRect` 产生的 `(-8, -8)` 隐形边框溢出与拉伸跳变，并记住最大化前状态使还原无缝落回原位；
  - **分层窗口 DPI 上下文隔离与防裁切边距**：`Win32GenieAnimator` 在创建与更新分层叠加窗期间自动同步源窗口的 `GetWindowDpiAwarenessContext`，防止多屏/混合 DPI 宿主下坐标偏移；引入按效果动态扩展的 `Win32GenieMathHelper.ResolveOverlayPadding`，彻底消除 `Suck` 旋涡、`FlipCollapse` 3D 翻折与 `FadeSlide` 下滑的边缘裁切；
  - **修复 ANGLE / WGL 窗口过渡快照次像素彩边**：`Win32AngleEglPresenter` 与 `Win32WglPresenter` 的 `TryCaptureGpuRasterSnapshot` 切换为 `SKPixelGeometry.Unknown` 并启用 `SkiaFontCache.SuppressLcdSubpixel()`，使透明圆角窗口过渡快照文字纯净无彩边；
  - **Linux X11 真实 Dock/面板图标坐标支持**：`X11Window` 新增 EWMH `_NET_WM_ICON_GEOMETRY` 读取与 `X11GenieAnimator.TryResolveIconGeometryTarget` 边缘推导，自动对齐 GNOME / KDE Plasma / Plank / XFCE 等桌面面板图标。
- **修复 Demo 托盘菜单预览提示文案**：`DemoContext.PlayMinimizeEffectPreview` 统一显示当前全部 5 种最小化效果名称。

### 新增与发布体系更新
- **GitHub Packages 与 Release 各 .NET 版本演示包自动化发布**：
  - 新增 `samples/MacUI.Sharp.Demo.Package` 打包工程并升级 `.github/workflows/release.yml`（启用 `packages: write`），每次发版自动为全部 5 个目标框架构建并验证精简版 Windows x64 演示程序（含 ANGLE Direct3D 11 `av_libglesv2.dll`、SkiaSharp 与 HarfBuzz 原生库，单包仅 ~9.4 MB）；
  - 同步推送 5 个独立版本包至 **[GitHub Packages](https://github.com/xiaobai-Lethe/MacUI.Sharp/packages)**（`MacUI.Sharp.Demo.Net48`、`MacUI.Sharp.Demo.Net8`、`MacUI.Sharp.Demo.Net9`、`MacUI.Sharp.Demo.Net10`、`MacUI.Sharp.Demo.Net11`），并在 GitHub Release 附件同步提供 5 个绿色 `.zip` 压缩包（`MacUI.Sharp.Demo-win-x64-net*.zip`），解压双击即可运行。

### 测试与验证
- 新增 12 项窗口坐标与任务栏按钮匹配单元测试（`PlatformGenieTransitionTests` 覆盖 Win11/Win10 任务栏按钮评分与多窗消歧、全部 5 种最小化动效 `p=0` 精确起点与 `p=1` 真实图标落点、负坐标多屏与鼠标锚点回退、Linux `_NET_WM_ICON_GEOMETRY` 推导），全 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）共 **2,630 / 2,630 项测试 100% 通过**，0 警告 0 错误。

---

## [V0.3-RC3] - 2026-12-14

**MacUI.Sharp** GPU 与 CPU 全链路深度性能优化版本（对应 NuGet 包版本 `0.3.0-rc.3`），对标 Avalonia 与 AntdUI 底层渲染架构，带来持久 GPU 离屏层局部脏矩形重绘、事件驱动 0% 空闲唤醒、自由解锁动画帧率、零拷贝 CPU 软件渲染专项加速、`.NET Framework 4.8` ANGLE D3D11 原生架构修复以及无彩边中文字体与过渡动画优化。

### 新增功能
- **三档性能模式（`MacPerformanceMode`）与自由帧率解锁（`MacFrameRateLimitMode`）**：
  - 新增 `MacConfig.PerformanceMode`（`HighQuality` 极致画质 / `Balanced` 智能均衡默认 / `PowerSaver` 极致省电）与 `MacAppBuilder.UsePerformanceMode(...)`，一键平衡液态玻璃画质、低频动画频率与显存预算（96 / 48 / 24 MB）；
  - 彻底取消原 120 / 240 FPS 固定上限，新增 `MacConfig.FrameRateMode`（`AutoVSync` / `FixedCap` / `Unlimited`）、`MacConfig.TargetFps`（支持 15–10,000 任意自定义帧率）、`MacConfig.UnlockFrameRate` 与 `MacAppBuilder.UseTargetFps(...)` / `.UseUnlimitedFrameRate(...)`，解锁或超频时动态关闭 GPU VSync（`eglSwapInterval(0)` / `wglSwapIntervalEXT(0)` / `glXSwapInterval*(0)`），且静止页面依然自动回落 **0 FPS / 0% CPU & GPU**。
- **零分配实时性能遥测（`MacFrameTelemetry`）与 Demo 性能监控浮窗（HUD）**：
  - `MacWindowRoot.Telemetry` 零 GC 记录实时 FPS、最近/平均 CPU 帧耗、局部重绘占比、本帧脏区面积占比、裁剪跳过控件数、活跃动画/定时唤醒数、GPU 缓存显存（MB）与当前渲染 API；
  - Demo 设置抽屉新增「性能与帧率」分区（三档性能模式 + 帧率上限选择器 + 右下角轻量实时性能监控 HUD 开关，中英文双语，HUD 本身零唤醒开销），并支持 CLI 参数 `--perf-mode`、`--fps`、`--show-hud`。

### GPU & CPU 性能优化
- **Avalonia 风格持久 GPU 离屏层 + 脏矩形局部重绘**：
  - `SkiaSurfaceHost` 为 GPU 后端维护持久离屏渲染层，Win32（ANGLE D3D11 / WGL）与 Linux（EGL / GLX）均解锁无闪烁脏矩形局部重绘，每帧以 `SKBlendMode.Src` 单次 Quad Blit 输出到交换链（完整保留 Mica/Acrylic 透明窗体且像素与全量重绘逐字节一致）；
  - 窗口最小化或静止超时（10s / 5s / 2s）后自动调用 `GRContext.PurgeUnlockedResources(false)` 回收闲置显存。
- **事件驱动按需唤醒与低频动画分频**：
  - `MacElement` 新增 `GetNextAnimationWakeDelaySeconds()` 精准唤醒协议：11 个输入控件光标改为 530 ms 精准唤醒并仅重绘光标脏区；`MacToastManager` / `MacNotificationCenter` 停留期 0 FPS；`MacProgressRing` / `MacStatusBar` 严格 12 步/秒步进；`MacProgressBar`（不确定态）/ `MacSkeleton` / `MacTourOverlay` 按三档模式自动 60 / 30 / 20 FPS 分频；`MacScrollBar` / `MacCarousel` / 动图 `MacImage` 同步接入精准定时休眠；
  - Win32 事件循环仅在连续满帧动画期间开启 `timeBeginPeriod(1)`，低频或空闲立即释放高精度系统时钟。
- **Skia 零每帧分配、多级缓存与视口双裁剪**：
  - `SkiaSurfaceHost.BorrowCanvas()` 持久复用 `SkiaMacCanvas` 实例并复用 `SKRoundRect` 缓冲，`MacWindowRoot.StepAnimations` 零堆分配（130 控件树实测仅 `0.20 B/次`、`wakeAlloc = 0 B`）；
  - 新增 `SkiaBlurFilterCache`（含 `Balanced` 0.5× 降采样模糊链）、AntdUI 风格 `SkiaShadowBitmapCache`（离屏阴影贴图缓存）、`SkiaFontCache`、折行布局与 `SKTextBlob` 三级 LRU 缓存，以及 **128×128 预烘焙平铺毛玻璃颗粒纹理**（消除逐像素 Perlin 噪声计算，2560×1640 Retina 单帧提速 2.38×）；
  - `MacScrollViewer` 与 `MacElement.Render` 接入视口/脏区双裁剪，实测 1280×800 30 张液态玻璃卡片窗口单按钮局部重绘降至 **0.16 ms**。
- **CPU 软件渲染专项提速（对标 Avalonia `FramebufferManager` + AntdUI 局部 Blit）**：
  - `Win32SoftwarePresenter` 升级为 Skia 零拷贝直绘 `CreateDIBSection` + 脏矩形局部 `BitBlt`（消除每帧 32 MB `ReadPixelsTo` + `StretchDIBits` 双倍拷贝）并移除阻塞式 `DwmFlush()`；`X11SoftwarePresenter` 同步零拷贝直绘 + 缓存 `XImage` 局部 `XPutImage`；
  - CPU 软件 `Balanced` 模式改用光学半透明磨砂玻璃（避免单核 CPU 逐卡片跑 20 次 `SaveLayer(Backdrop)` 高斯卷积，GPU 后端毛玻璃保持不变），实测 30 张液态玻璃卡片整窗软件重绘从 `85.78 ms` 降至 **`12.63 ms`（提速 6.8×）**。

### 问题修复
- **修复 `.NET Framework 4.8` 64 位进程加载 32 位 `av_libglesv2.dll` 失败导致回退 WGL**：为 `MacUI.Sharp.Win32` 补齐 `net48` 多架构原生 DLL 拷贝规则（`x64/`、`x86/`、`arm64/` 及 NuGet `buildTransitive/net48/MacUI.Sharp.Win32.targets`），并增加 `Assembly.Location` 探测路径，使 `.NET Framework 4.8` 零配置直接命中 **ANGLE Direct3D 11** 硬件加速。
- **修复切页加载与顶部标题文字发彩、断笔与重影**：`CaptureSnapshot` 与 GPU 离屏层改用 `SKPixelGeometry.Unknown` 并强制抑制透明底 LCD ClearType 次像素（消除透明预乘 RGB 红蓝彩边），保持高分屏清晰快照分辨率；默认 `MacTextRenderingMode.Auto` 切换为纯净 macOS 灰度网格对齐抗锯齿；优化 `SlideVertical` / `SlideHorizontal` / `ZoomFade` / `SpringReveal` 淡出淡入交错曲线，消除新旧页面顶部标题重叠重影。

### 测试与文档
- 新增 35 项性能、缓存、局部重绘、视口裁剪、无彩边中文字体与基准单元测试（`PerformanceSchedulingTests`、`RetainedPartialRepaintAndCullingTests`、`SkiaCachingAndPerformanceModeTests`、`PerformanceBenchmarkTests`），全 5 个目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）共 **2,570 / 2,570 项测试 100% 通过**，0 警告 0 错误。
- 在线文档站新增《性能模式、自由帧率解锁与渲染优化》专题指南，并同步更新 NuGet 模板包与所有文档至 `0.3.0-rc.3`。

---

## [V0.3-RC2] - 2026-12-14

**MacUI.Sharp** 动效流畅度与多线程体验全面升级版（对应 NuGet 包版本 `0.3.0-rc.2`），彻底解决全屏/最大化切换割裂、页面与全屏过渡动画掉帧、全屏动效切换区分度不足、首页点击「设置」抽屉未弹出等问题，并正式引入 UI 线程 `SynchronizationContext` 与异步后台任务调度能力。

### 新增功能
- **6 种全屏 / 最大化平滑过渡动画（`MacWindowMaximizeEffect`）与 6 种最小化动效（`MacWindowMinimizeEffect`）**：
  - 全屏/最大化与还原全面接入双快照合成过渡，彻底消除原生切换的画面割裂与布局跳变，支持 6 种视觉鲜明的可选效果：`SmoothMorph`（丝滑双帧形变）、`SpringZoom`（苹果两段式回弹弹簧缩放）、`LiquidExpand`（macOS 26 液态玻璃圆角脉冲 + 双层青白流光边框 + 对角光扫）、`CrossFade`（零拉伸电影级交叉淡化）、`GlassBlur`（macOS 空间景深毛玻璃聚焦）与 `None`（系统原生直切）；
  - 最小化/还原动效在原有 `Genie`、`Scale`、`None` 基础上新增 `FadeSlide`（轻滑淡出）、`Suck`（经典旋涡吸点）与 `FlipCollapse`（3D 轻翻折收起）；
  - 统一接入 `IPlatformWindow.MaximizeEffect` / `PlayMaximizeEffectPreview()`、`MacConfig.SetMaximizeEffect(...)`、`MacAppBuilder.UseMaximizeEffect(...)`，并在 Demo 设置抽屉、首页概览与「进阶控件与实验功能」页面提供 6×6 实时切换、时长调节与一键预览。
- **原生 UI 线程 `SynchronizationContext` 与异步防卡顿调度（`MacDispatcher` / `MacUiSynchronizationContext`）**：
  - `Win32PlatformHost.Run` 与 `LinuxPlatformHost.Run` 自动安装 `MacUiSynchronizationContext`，在按钮回调等事件中使用 `async` / `await`（如 `await Task.Run(...)` 或 `await HttpClient.GetAsync(...)`）后自动安全切回 UI 线程，既不卡死界面也无需手写繁琐回调；
  - 新增 `MacDispatcher.RunBackgroundAsync`（支持同步/异步委托、泛型返回值、`CancellationToken` 以及自动回切 UI 线程的 `onUiCompleted` / `onUiError`）、`InvokeTaskAsync`、`UiThreadId`、`CheckAccess()` 与 `VerifyAccess()`。

### 问题修复
- **彻底修复部分页面过渡动画与全屏动画掉帧卡顿**：
  - **页面/标签过渡 GPU 离屏快照缓存（`IMacCanvasSnapshotProvider`）**：`SkiaMacCanvas` 实现单次 HiDPI GPU/光栅离屏纹理捕获（`CaptureSnapshot` / `TryDrawSnapshot`），`MacTransitionContentControl` 与 `MacTabView` 在过渡开始时将新旧页面各绘制一次到离屏纹理，后续帧仅以单次硬件双线性贴图合成（消除缩放过渡每帧重复触发数十次嵌套 `SaveLayer` + 液态玻璃高斯模糊造成的 GPU 阻塞）；
  - **修复静止后首帧 `dt` 跳变**：`MacWindowRoot` 新增静止到动画状态的首帧时钟锚定与单帧步长上限（`≤ 1/30s`），彻底杜绝点击后首帧直接跳过 60%+ 动画进度；
  - **高精计时与垂直同步**：Windows `Win32PlatformHost` 与 `Win32GenieAnimator` 接入 `winmm.dll` `timeBeginPeriod(1)` 消除默认 15.6 ms 睡眠抖动，分层窗口动画同步至 `DwmFlush()` 显示器 VBlank；Demo 默认 `TargetFps = 0` 自动匹配 60/120/144/240 Hz 原生刷新率；
  - **分层窗口零拷贝直绘与预模糊加速**：Win32 与 X11 全屏/最小化动画改为 `SKSurface.Create` 零拷贝直绘 DIB / XImage 缓冲（省去每帧 15–33 MB 内存拷贝）+ 脏区局部清屏 + 零模糊三层柔边阴影；`GlassBlur` 改为动画前一次性生成 1/4 分辨率预模糊快照（单帧从 ~140 ms 降至 ~1.5 ms）；Win32 窗口快照优先在 ANGLE/WGL GPU 上下文离屏抓取，点击响应快 10× 以上；
  - **修复双帧混合中心半透明穿透**：修正 `MacWindowMaximizeRenderer` 的 Porter-Duff SrcOver 合成公式，过渡中段窗口保持 100% 实心不透桌面。
- **修复全屏动效切换后视觉区分度不足**：重塑 5 种全屏动画的运动曲线与光学表现（`CrossFade` 独立双矩形零拉伸淡化、`SpringZoom` 可见回缩+阻尼弹簧回弹、`LiquidExpand` 流光圆角与对角光扫、`GlassBlur` 高帧率景深聚焦模糊），每一种切换效果立即可辨。
- **修复 Demo 首页概览点击「设置」无法弹出设置抽屉，点其他控件才弹出**：根因为 `MacDrawer` 未重写 `HasActiveAnimation`，在静止页面上触发 `Open()` 后首帧绘制完（`SlideProgress = 0`）按需渲染循环便进入休眠，直至其他动画唤醒才滑出；同步排查并补齐了全部 **31 个**带有 `OnAnimationTick` 控件（`MacDrawer`、`MacToastManager`、`MacNotificationCenter`、`MacTourOverlay`、`MacSwitch`、`MacSegmentedControl`、`MacProgressBar`、`MacProgressRing`、`MacSkeleton`、`MacExpander`、`MacCollapse`、`MacCarousel`、`MacStatistic` 等）的 `HasActiveAnimation` 实现，保持待机 0% CPU 同时确保任意交互动画即时流畅响应；标题栏「设置」按钮同步支持再次点击收起抽屉。

### 测试与文档
- 新增 `V03WindowTransitionsTests` 12 项全量测试（涵盖 6×6 动效数学与像素区分度验证、GPU/Skia 快照单次渲染断言、`MacDrawer` 等动画唤醒断言及 `MacDispatcher` 跨线程 `SynchronizationContext` 验证），5 个目标框架共 **2,395 项**单元测试 100% 通过。
- 同步更新在线文档与 NuGet 模板包至 `0.3.0-rc.2`。

---

## [V0.3-RC] - 2026-12-14

**MacUI.Sharp** 第三代候选版本（对应 NuGet 包版本 `0.3.0-rc.1`），正式推出**全套 Apple 级页面、标签页、弹窗与主题过渡动画引擎**，并在 14 页双语 Demo 中提供开箱即用的「过渡动画预览实验室」。

### 新增功能
- **画布图层级透明度合成（`IMacCanvas.SaveLayer`）**：为 `IMacCanvas`、`SkiaMacCanvas`（复用零逐帧分配 `_layerPaint`）与 `RecordingCanvas` 新增 `SaveLayer(float opacity, MacRect? bounds = null)`，支持任意控件子树 GPU 硬件加速整体淡入淡出。
- **通用过渡容器与 8 种仿苹果过渡效果（`MacTransitionContentControl` / `MacPageTransitionKind`）**：
  - 内置 8 种过渡模式：`SlideVertical`（macOS 系统设置上下轻滑）、`SlideHorizontal`（左右推进）、`CrossFade`（柔和交叉淡入淡出）、`ZoomFade`（微缩放淡入）、`SpringReveal`（苹果物理弹簧微过冲切入）、`ScalePush`（iOS/macOS 导航栈景深卡片推进）、`FlipFade`（水平轻翻页淡入）与 `None`（无动画直切）；
  - 自动感知 `Forward` / `Backward` 切换方向，支持快速连续点击安全打断并清理旧子树，`RenderOnDemand` 在动画结束瞬间自动恢复 0% 静止待机。
- **`MacTabView` 方向感知内容滑切**：切换标签页时，下方内容区根据新旧索引自动向左/向右滑动并交叉淡入，与顶部胶囊滑块同步节奏，支持自定义 `ContentTransition` 与 `TransitionDurationSeconds`。
- **模态弹窗、Sheet、菜单浮层与主题平滑过渡**：
  - `MacWindowRoot` 新增 `MacAlertDialog` 弹簧微缩放进出场、`MacSheet` 顶部滑入滑出（关闭时立即清空 `ActiveOverlay` 保持完全 API 兼容）以及深浅/风格切换时的柔和主题过渡幕；
  - `MacPopupLayer` 为右键菜单、下拉列表与弹层新增轻盈弹入动画（`0.16s` 缩放 + 淡入）。
- **全局动效配置与无障碍开关（`MacConfig`）**：新增 `MacConfig.DefaultPageTransition`、`PageTransitionDurationSeconds`、`EnableThemeTransition`、`SetPageTransition(...)` 与 `MacConfig.ReduceMotion`（减弱动态效果无障碍全局开关）。

### 优化与更新
- **14 页双语 Demo 全面接入动态过渡与「过渡动画预览实验室」**：
  - 左侧 14 页导航全部接入 `MacTransitionContentControl`，按菜单顺序自动识别前进/后退方向平滑切换；
  - 「进阶控件与实验功能」页面顶部新增交互式 **过渡动画预览实验室**：一键切换并实景预览全部 8 种过渡效果、实时调节时长（`120–650 ms`）、体验前后翻卡、弹窗微缩放、顶部 Sheet 滑出、深浅主题平滑过渡及动画标签页；
  - 首页概览与设置抽屉均同步接入过渡动画选择器、时长滑块与「减弱动态效果」开关。
- **测试与文档**：新增 `V03TransitionAnimationTests` 11 项全量回归测试，5 个目标框架共 **2,330 项**单元测试 100% 通过；在线文档站新增《页面、标签页与浮层过渡动画》完整章节。

---

## [V0.2-RC4] - 2026-12-14

**MacUI.Sharp** 平台与交互全面完善版（对应 NuGet 包版本 `0.2.0-rc.4`），一次性解决 Windows/Linux 原生材质、`.NET 4.8` GPU 后端、全控件中文 IME、多窗口资源回收与模态阻塞、拖拽缩放及右键菜单等 P0/P1 核心体验问题。

### 问题修复
- **修复 Windows 11 `Mica / Acrylic / Tabbed` 透明材质被窗体底色遮挡**：`MacWindowRoot` 新增 `ResolveBackdropSurfaceColor` 按深浅模式自动应用半透明窗体着色彩度并透明清屏；`Win32Window` 在开启材质时透传透明支持并启用 `ANGLE` 的 `EGL_DIRECT_COMPOSITION_ANGLE`（不支持时自动回退），让 Windows 11 桌面原生玻璃材质真实显现。
- **修复 `.NET Framework 4.8` 下 `ANGLE D3D11` 未命中而回退 `WGL`**：为 Demo 与官方模板项目配置 `<Prefer32Bit>false</Prefer32Bit>`，并在 `Win32AngleEglPresenter.GetCandidateAngleLibraryPaths` 中按当前进程架构优先加载 `runtimes/<rid>/native/av_libglesv2.dll` 与 `<arch>/av_libglesv2.dll`。
- **补齐全部 9 个输入控件的中文 IME 光标跟随**：为 `MacCodeEditor`、`MacCommandPalette`、`MacAutoCompleteBox`、`MacEditableComboBox`、`MacTagInput`、`MacPropertyGrid`、`MacDataGrid`、`MacNumericUpDown` 与 `MacOtpInput` 完整实现 `GetImeCaretRect()`，彻底消除候选框停留在左上角或旧位置的问题；同时为 `MacCodeEditor` 补齐 `OnImeComposition` 内联中文预编辑下划线绘制。
- **修复多窗口关闭后句柄/上下文泄漏与原生模态父窗未禁用**：`Win32PlatformHost` 与 `LinuxPlatformHost` 自动移除并释放已关闭的子窗口；`MacWindowOptions` 新增 `OwnerHandle` / `IsModal` 并由 `MacWindowManager.OpenDialog` 自动透传——Windows 端调用 `EnableWindow` 真正禁用/恢复父窗体输入，Linux X11 端设置 `XSetTransientForHint` 与 `_NET_WM_STATE_MODAL`。
- **修复 Linux Wayland 会话下的无窗保护与 X11 跨线程唤醒**：`LinuxPlatformHost.ShouldUseNativeWayland` 在检测到 XWayland `DISPLAY` 且未显式指定 `WaylandShm/WaylandEgl` 时自动保护性回退至交互完备的 `X11Window`；`PostToUiThread` 补齐 X11 `_MACUI_WAKE` `ClientMessage` 即时唤醒与 XIM `XNSpotLocation` 光标同步。

### 优化与更新
- **Win32 拖拽边框缩放同步重绘（Live Resize）**：监听 `WM_ENTERSIZEMOVE` / `WM_EXITSIZEMOVE`，缩放拖拽期间在 `WM_SIZE` 同步执行 `RenderNow()`，显著提升高分屏缩放跟手度。
- **文本框内置中英文右键菜单**：`MacTextField`、`MacTextArea` 与 `MacCodeEditor` 默认内置右键编辑菜单（撤销/重做/剪切/复制/粘贴/全选），自动随 `MacLocalization` 切换简中与英文，并经 `PopupPositioner` 自动防裁切定位。
- **CI 模板端到端构建验证与全面回归测试**：`.github/workflows/ci.yml` 新增 `dotnet new install` → `macui-app` / `macui-mvvm` 脚手架生成与构建实测；新增 `V02RC4PolishTests` 8 项回归测试，5 个目标框架共 **2,275 项**测试 100% 通过。

---

## [V0.2-RC3] - 2026-12-14

**MacUI.Sharp** 热修复候选版本（对应 NuGet 包版本 `0.2.0-rc.3`），彻底修复 GPU 多缓冲交换链闪烁与窗口启动白屏闪动问题，并补齐 WGL 垂直同步。

### 问题修复
- **彻底修复 GPU 渲染画面交替闪烁（有时正常、有时来回闪动）**：`WGL`（双缓冲）、`ANGLE D3D11`（DXGI Flip-Discard）、`EGL`、`GLX`、`Vulkan` 与 `Wayland` 等 GPU 多缓冲交换链在每次 `SwapBuffers` 后会轮换或丢弃后缓冲内容，不会保留上一帧像素；此前 `MacWindowRoot` 无条件启用脏矩形局部裁剪重绘，导致悬停控件、点击输入框或切换「经典 Sequoia / 液态玻璃」时仅重绘局部矩形，进而把未更新的旧后缓冲交换上屏造成前后两帧剧烈闪烁。现新增 `MacWindowRoot.SupportsPreservedBackBuffer` 与 `SupportsPartialRepaint` 能力判定：
  1. 所有 GPU 多缓冲交换链自动执行零闪烁全帧 `Clear + Render`；
  2. 仅单缓冲持久表面（`RenderBackendType.Software` 与无头测试画布）启用局部脏矩形裁剪，并在液态玻璃模式下自动扩展模糊采样边距至 `24 DIP`，避免毛玻璃边界接缝。
- **消除 Win32 窗口启动首帧白屏闪动**：`Win32Window.Show()` 调整为先将首帧预渲染进交换链再调用 `ShowWindow(SW_SHOW)`，避免 DWM 在首次绘制完成前展示未初始化的纯白空白帧。

### 优化与更新
- **为 Windows OpenGL（`WGL`）启用垂直同步（VSync）**：通过 `wglSwapIntervalEXT(1)` 锁定显示器刷新同步，消除高刷屏幕上的画面撕裂。
- **Demo 引擎读数同步说明**：`ProStudioPage` 在 GPU 多缓冲后端下自动显示「GPU 多缓冲自动全帧防闪烁」状态提示。
- **测试与项目规范完善**：新增 `MacWindowRoot_PartialRepaint_AutomaticallyUsesFullFrameOnMultiBufferedGpuBackends` 回归测试（5 个目标框架共 **2,235 项**测试 100% 通过）；新增 `AGENTS.md` 固化「每次修复必递增发布新 Release 版本并在 Release 正文写明本次修复与更新」的开发规范。

---

## [V0.2-RC2] - 2026-12-14

**MacUI.Sharp** 热修复候选版本（对应 NuGet 包版本 `0.2.0-rc.2`），修复 Windows 文本输入时的 IME 递归溢出崩溃。

### 问题修复
- **修复 Windows 输入文字时触发 `StackOverflowException` 卡死/闪退**：Windows `imm32.dll` 在 `ImmSetCompositionWindow` / `ImmSetCandidateWindow` 内部会同步发送 `WM_IME_NOTIFY (IMN_SETCOMPOSITIONWINDOW / IMN_SETCANDIDATEPOS)`；此前 `Win32Window.WndProc` 对所有 `WM_IME_NOTIFY` 无条件回调 `ApplyWin32ImePosition()` 导致无限递归栈溢出。现已加入三层防护：
  1. `ApplyWin32ImePosition` 重入保护标志（`_isApplyingImePosition`）；
  2. `WM_IME_NOTIFY` 仅响应 `IMN_OPENCANDIDATE` 与 `IMN_CHANGECANDIDATE`（`Win32ImeHelper.ShouldUpdateImePositionOnNotify`）；
  3. 缓存上次物理像素光标区域避免重复无效调用，并将 `HandleImeComposition` 中的位置更新移至释放 `hImc` 之后。
- **修复未覆写 `OnImeComposition` 控件的中文 IME 上屏丢失**：修正 `Win32Window` 与 `X11Window` 在提交 IME 结果时的回退条件（仅检查 `!committedArgs.Handled`，不再错误要求 `ImeComposition == null`），确保 `MacCodeEditor`、`MacCommandPalette`、`MacAutoCompleteBox`、`MacTagInput`、`MacPropertyGrid` 等仅覆写 `OnTextInput` 的控件也能正常接收中文输入法上屏，同时 `MacTextField` / `MacTextArea` 不会重复输入。
- 新增 3 项回归测试（含 Windows 真实显示 `Win32Window` 后连续调用 `SetImeCaretRect`、同步派发 `WM_IME_STARTCOMPOSITION` / `WM_IME_NOTIFY` 与 IME 上屏回退验证），5 个目标框架共 **2,230 项**测试全部通过。

---

## [V0.2-RC] - 2026-12-14

**MacUI.Sharp** 第二候选版本（对应 NuGet 包版本 `0.2.0-rc.1`），聚焦 **Windows（Win32）** 与 **Linux（X11 / 原生 Wayland）** 桌面原生集成、渲染引擎效率升级、无障碍访问、轻量 MVVM 与官方 `dotnet new` 脚手架模板，持续全量支持 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`。

### 新增功能

#### 原生桌面集成与窗口能力（P0）
- **原生文件与目录选择器（`MacFileDialog`）**：统一封装 `OpenFile`、`OpenFiles`、`SaveFile`、`OpenFolder` 及其异步重载；Windows 自动对接 `comdlg32` / `shell32` 系统对话框，Linux 自动探测并调用 `zenity` / `kdialog`。
- **操作系统文件拖放（`FilesDropped`）**：Windows 接入 `WM_DROPFILES`、Linux 接入 `XDND` 协议，拖入文件后自动按命中区域冒泡至 `MacElement.OnFilesDropped`，并派发窗口级 `MacWindowRoot.FilesDropped` 事件。
- **多窗口协调与模态子窗口（`MacWindowManager`）**：支持随时通过 `MacWindowManager.Open(...)` 与 `OpenDialog(...)` 打开独立工具窗口或模态对话框，自动同步 `MacConfig` 主题/语言/材质，并在焦点切换时自动更新 `MacUIContext`。
- **可取消窗口关闭拦截（`Closing`）**：点击关闭按钮或按下 `Alt+F4` 前触发 `MacWindowRoot.Closing`（`MacWindowClosingEventArgs`），设置 `e.Cancel = true` 即可拦截并提示保存未保存更改。
- **窗口图标、任务栏进度、系统材质与主题跟随**：
  - `SetWindowIcon(MacImageSource)`：Windows 设置 `WM_SETICON`（大小图标），Linux 写入 EWMH `_NET_WM_ICON`。
  - `SetTaskbarProgress(state, progress)`：Windows 通过 `ITaskbarList3` 在任务栏图标上显示正常/不确定/暂停/错误进度。
  - `SetBackdrop(MacWindowBackdropType)`：支持 Windows 11 原生 `Mica`、`MicaAlt` / `Tabbed`、`Acrylic` 背景材质与 Linux KDE Blur-Behind，并可通过 `MacConfig.SetBackdrop(...)` 全局同步。
  - **跟随系统外观（`MacConfig.FollowSystemTheme`）**：Windows 监听注册表 `AppsUseLightTheme` 变化，Linux 探测 XDG Portal / `gsettings` / `GTK_THEME`，实时自动切换浅色/深色模式。
- **原生子控件嵌入容器（`MacNativeControlHost`）**：配合 `Win32NativeChildHost`（`HWND`）与 `X11NativeChildHost`（X11 `Window`）在控件树中嵌入 WebView2、VLC 或其他原生子窗口，自动按高分屏比例同步物理像素区域。
- **窗口级快捷键管理（`MacHotkeyManager`）**：提供 `root.Hotkeys.Register(...)` 与 `MacAppBuilder.UseHotkey(...)`，支持按 ID 替换与 `IDisposable` 自动注销。

#### 渲染与多媒体引擎升级（P1）
- **脏矩形局部重绘（`MacDirtyRectTracker`）**：默认开启 `MacWindowRoot.EnablePartialRepaint`，将局部控件更新合并为最小脏区域并在重绘时裁剪光栅化范围，大面积变化或透明窗口自动回退全屏重绘。
- **HarfBuzz 复杂文字塑形（`SkiaHarfBuzzTextShaper`）**：接入 `SkiaSharp.HarfBuzz`，支持代码连字、Emoji ZWJ 组合及阿拉伯语/希伯来语/天城文等复杂脚本，内置线程安全 LRU 缓存与优雅回退。
- **多帧动图播放（`MacAnimatedImageData` & `SkiaAnimatedImageDecoder`）**：`MacImage` 原生支持多帧 GIF、动态 WebP 与程序化帧序列，提供 `PlayAnimation`、`ResetAnimation()` 与循环次数控制。
- **完整多图层彩色 SVG（`MacSvgDocument`）**：`MacSvgIcon.FromSvgXml(...)` 与 `FromSvgFile(...)` 现已支持解析完整 W3C SVG 文档，涵盖 `<defs>`、线性/径向渐变、`<clipPath>`、`<g>` 嵌套与基础几何图形。
- **跨平台无障碍访问（Accessibility）**：新增 `MacAccessibilityTreeBuilder`，Windows 接入原生 UI Automation（`Win32AccessibilityProvider`），Linux 接入 AT-SPI2 桥接（`LinuxAccessibilityBridge`）。

#### 平台拓展、MVVM 与官方脚手架（P2）
- **Linux 原生 Wayland 可选启用**：新增 `WaylandWindow` 与 `MacAppBuilder.PreferWayland()`（`MacPlatformOptions.PreferWayland`），支持 `WaylandShm` / `WaylandEgl` 与透明圆角，在非 Wayland 会话下自动无缝回退 X11。
- **Windows Vulkan 硬件探测桥接（`Win32VulkanPresenter`）**：在显式开启 `EnableVulkan` 时校验物理设备、驱动黑名单与 Win32 Surface 导出，不满足条件时记录诊断日志并自动回退 ANGLE / WGL / 软件渲染。
- **轻量 MVVM 绑定（`MacBindableObject`）**：提供零样板 `SetProperty`、`Subscribe` 以及面向 `MacLabel`、`MacTextField`、`MacTextArea`、`MacCheckBox`、`MacSwitch`、`MacSlider`、`MacProgressBar` 与可见性/可用性的一行绑定扩展。
- **官方 `dotnet new` 项目模板包（`MacUI.Sharp.Templates`）**：发布独立 NuGet 模板包，内置 `macui-app`（标准桌面应用）与 `macui-mvvm`（MVVM 多窗口工作台）两套脚手架，支持 `-f net48|net8.0|net9.0|net10.0|net11.0` 与 `--lang zh-CN|en-US`。

#### 示例、测试、文档与发布流程
- 14 页双语 Demo 设置抽屉新增「跟随系统外观」与「窗口背景材质」实时切换，并启用品牌窗口图标与全局快捷键（`Ctrl+Shift+D` / `Ctrl+Shift+G` / `Ctrl+Shift+L`）；进阶页面新增「V0.2 新能力体验」专区。
- 443 项 xUnit v3 单元测试在 5 个目标框架（`net48` / `net8.0` / `net9.0` / `net10.0` / `net11.0`）上共 **2,215 次**执行 100% 通过。
- CI 与 Release 工作流同步打包并发布第 5 个 NuGet 包 `MacUI.Sharp.Templates`。
- 文档站新增《V0.2 平台能力与脚手架指南》并更新统一封装与平台后端文档。

---

## [V0.1-RC] - 2026-12-14

**MacUI.Sharp** 首个公开候选版本（对应 NuGet 包版本 `0.1.0-rc.1`），面向 Windows（Win32）和 Linux（X11），支持 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`。

### 新增功能

#### 视觉风格与多语言
- **双风格界面**：内置经典 macOS Sequoia 与 macOS 26 液态玻璃（Liquid Glass）两种风格，支持浅色/深色模式和 8 种系统强调色，可随时热切换。
- **内置中英文切换（`MacLocalization`）**：支持应用运行时无刷新切换简体中文与英文，日历、弹窗、引导浮层、图表空态、表格与文件对话框均自动跟随语言变化。

#### 125 个界面控件与组件
- **窗口与表面（14）**：`MacWindowRoot`、`MacTitleBar`、`MacTrafficLights`、`MacToolbar`、`MacSidebar`、`MacCard`、`MacGlassPanel`、`MacBorder`、`MacGroupBox`、`MacDivider`、`MacExpander`、`MacImage`、`MacImagePreview`、`MacWatermark`。
- **布局与双向滚动（10）**：`MacStackPanel`、`MacGrid`、`MacDockPanel`、`MacWrapPanel`、`MacUniformGrid`、`MacViewbox`、`MacResizablePane`、`MacSplitView`、`MacScrollViewer`（支持横向+纵向平滑滚动）、`MacScrollBar`（支持水平/垂直方向）。
- **按钮家族（13）**：`MacPushButton`、`MacIconButton`、`MacToggleButton`、`MacToggleButtonGroup`、`MacSplitButton`、`MacDropDownButton`、`MacRepeatButton`、`MacHyperlinkButton`、`MacFloatButton`、`MacBackButton`、`MacHelpButton`、`MacDisclosureButton`、`MacStepper`。
- **菜单与浮层（12）**：`MacMenuBar`、`MacContextMenu`、`MacCommandPalette`（`⌘K`）、`MacPopover`、`MacPopup`、`MacTooltip`、`MacAlertDialog`、`MacSheet`、`MacDrawer`、`MacToastManager`、`MacNotificationCenter`、`MacTourOverlay`。
- **选择器与开关（13）**：`MacSwitch`、`MacCheckBox`、`MacRadioButton`、`MacSegmentedControl`、`MacPopUpButton`、`MacComboBox`、`MacEditableComboBox`、`MacAutoCompleteBox`、`MacMultiSelect`、`MacCascader`、`MacTagInput`、`MacCheckBoxList`、`MacTransfer`。
- **文本与专业输入（11）**：`MacLabel`、`MacTextField`、`MacSearchField`、`MacTextArea`、`MacNumericUpDown`、`MacOtpInput`、`MacKeyRecorder`、`MacCodeEditor`（支持 C#/JSON/SQL/XML/Markdown 语法高亮、搜索高亮与括号匹配）、`MacFileUploadDragger`、`MacSearchHighlightText`、`MacSelectableText`。
- **日期、时间与取色（7）**：`MacCalendar`、`MacDatePicker`、`MacDateRangePicker`、`MacTimePicker`、`MacColorWell`、`MacColorPicker`、`MacColorView`。
- **反馈与指示器（17）**：`MacAlertBanner`、`MacBadge`、`MacTag`、`MacAvatar`、`MacAvatarGroup`、`MacSkeleton`、`MacEmptyState`、`MacResultView`、`MacProgressBar`、`MacProgressRing`、`MacCapacityIndicator`、`MacSlider`、`MacRangeSlider`、`MacRatingIndicator`、`MacRelevanceIndicator`、`MacBatteryIndicator`、`MacSignalIndicator`。
- **导航与展示（14）**：`MacTabView`、`MacListView`、`MacBreadcrumb`、`MacPagination`、`MacSteps`、`MacPageHeader`、`MacCollapse`、`MacDescriptions`、`MacStatistic`、`MacTimeline`、`MacCarousel`、`MacPipsPager`、`MacMarkdownView`、`MacSvgIcon`（内置 SVG Path 解析器与 26 套常用矢量图标）。
- **数据表格、树与图表（7）**：`MacDataGrid`（支持十万行虚拟滚动）、`MacTableView`、`MacTreeView`、`MacTreeDataGrid`、`MacTreeSelect`、`MacVirtualListView`（支持百万级列表项）、`MacChart`（折线、面积、柱状、堆叠、饼图与环形图）。
- **专业工作区与系统托盘（7）**：`MacDockWorkspace`、`MacColumnView`（Finder 多栏浏览）、`MacPropertyGrid`、`MacStatusBar`、`MacFileDialogView`、`MacChatView`、`MacTrayIcon`（Windows `Shell_NotifyIconW` / Linux 托盘适配）。

#### 平台能力、统一封装与高分屏清晰度
- **统一快捷封装（`MacUI.Sharp.Facades`）**：新增 `MacApp` / `MacAppBuilder`、`MacConfig`、`MacMessage`、`MacNotification`、`MacModal`、`MacDrawerHost`、`MacDispatcher`（含防抖/节流）与 `MacEventHub`，数行代码即可构建桌面应用。
- **Windows 11 原生圆角与 Per-Monitor V2 高分屏**：消除不透明 Win32 窗口四角双层裁切黑边；新增 `PerMonitorV2` 启动清单元数据、ClearType 亚像素与物理像素基线对齐文字渲染（`MacTextRenderingMode`）。
- **按需渲染与增量布局**：界面静止时事件循环自动休眠，减少无谓重绘；加入圆角路径与毛玻璃噪点缓存。
- **真实字体测量与原生中文输入法**：使用 SkiaSharp `SKFont` 测量中英文混排与自动换行；Windows 接入 `Imm32` 实现候选框跟随光标，Linux 接入 `XIM` 支持 UTF-8 中文输入。
- **GPU 自动回退**：Windows 按 `ANGLE (D3D11) → WGL → CPU 软件渲染` 自动回退，Linux 按 `EGL → GLX → CPU 软件渲染` 自动回退，内置异常显卡驱动黑名单。
- **实验性「神奇效果」**：支持仿 macOS 的窗口最小化/还原曲线动画（Genie Effect）与缩放动画（Scale Effect），Windows 使用透明分层窗口渲染并屏蔽系统自带叠影动画。

#### 示例、测试与文档
- 内置 14 页中英双语 Demo（`MacUI.Sharp.Demo`），覆盖全部 125 个控件，并在设置面板中提供实验性神奇效果开关与高分屏文字清晰度切换。
- 426 项 xUnit v3 单元测试在 5 个目标框架上共 2,130 次执行全部通过。
- 上线基于 VitePress 的中文文档站：<https://xiaobai-lethe.github.io/MacUI.Sharp/>。

---

[V0.5-RC]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.5-RC
[V0.4-RC]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.4-RC
[V0.3-RC4]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.3-RC4
[V0.3-RC3]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.3-RC3
[V0.3-RC2]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.3-RC2
[V0.3-RC]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.3-RC
[V0.2-RC4]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.2-RC4
[V0.2-RC3]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.2-RC3
[V0.2-RC2]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.2-RC2
[V0.2-RC]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.2-RC
[V0.1-RC]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.1-RC
