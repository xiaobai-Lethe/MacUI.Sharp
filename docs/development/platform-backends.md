# 平台后端与 GPU 自愈降级深度解析

MacUI.Sharp（Series 0.7 / `V0.7-RC4`）面向 **Windows（Win32）** 与 **Linux（X11 + 原生 Wayland）** 桌面平台，通过 `IPlatformHost`、`IPlatformWindow`、`ISurfacePresenter` 及一系列 NativeAOT 安全的按需能力接口，实现了零第三方窗口框架（不依赖 WinForms / WPF / GTK / Qt / SDL）的原生桌面宿主；在 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`（含 `PublishAot=true` / `PublishTrimmed=true`）上均提供一致的窗口交互、输入法、多屏 HiDPI、系统托盘与 Skia 渲染API 自愈降级保障。

---

## 1. 通用呈现器降级与自愈引擎

Windows 与 Linux 宿主共用 `MacUI.Sharp` 核心库 `MacUI.Sharp.Abstractions` 命名空间中的多级回退组件与自愈策略，确保渲染API**既不会因驱动缺失/虚拟化环境无法启动，也不会因运行期 GPU 驱动重置（TDR）、休眠唤醒或远程桌面重连而黑屏崩溃**：

1. **`MacPlatformOptions`**：配置 `PreferredBackends` 候选优先级、`EnableVulkan`、`EnableDriverBlacklist`（默认 `true`）、`AdditionalBlacklistedRenderers`、`PreferWayland`、`EnablePerMonitorDpi`、`PerformanceMode`、`FrameRateMode` 与 `RenderOnDemand`。
2. **`GpuDriverBlacklist`**：默认拦截已知易导致 OpenGL / EGL 花屏、崩溃或性能劣化严重于直接 CPU 光栅化的软件模拟驱动标识（不区分大小写子串匹配）：
   - `llvmpipe`（Linux VM / 无头环境常见 Mesa CPU OpenGL 实现）
   - `SVGA3D`（VMware 虚拟显卡常见 GL 驱动）
   - `softpipe`（Mesa 旧版软件光栅化器）
   - `Microsoft Basic Render Driver`（Windows RDP / 无独立驱动的基础渲染器）
3. **`BackendFallbackSelector.Select<T>`**：按优先级遍历候选后端，将每一次成功/跳过/异常记录为结构化 `BackendAttemptRecord`，汇总输出到 `IPlatformWindow.BackendDiagnostics`。
4. **运行期自愈恢复与兜底遥测**：
   - `Win32AngleEglPresenter`、`Win32WglPresenter` 与 `X11GlxEglPresenter` 均内置**有界原位自愈窗口（10 秒滑动窗口内最多 3 次重建）**；发生上下文或表面丢失时自动清理失效原生句柄与 Skia `GRContext` 并在原地重建。
   - 若硬件路径在预算内无法恢复，通过 `UnrecoverableDeviceLoss` 交由 `Win32PresenterFactory.RecoverPresenter` / `X11PresenterFactory.RecoverPresenter`（内部调用 `CreateSoftwareFallbackWithDiagnostics`）无缝切换至零拷贝软件呈现器（Win32 `DIBSection` / X11 `XPutImage`），并累计更新 `TotalFallbackTransitions` 与 `LastFallbackReason`。
5. **零反射 NativeAOT 平台注册（`MacPlatformRegistry`）**：在 `.NET 8–11` 下由 `[ModuleInitializer]` 或 `MacDesktopApp.Create()` / `UseWin32()` / `UseLinux()` 静态注册宿主工厂，彻底规避裁剪与 NativeAOT 反射风险。

```mermaid
flowchart TD
    Start["创建平台窗口<br/>读取 MacPlatformOptions"] --> Route{"目标桌面会话"}
    Route -->|"Windows (Win32)"| WinOrder["Win32PresenterFactory<br/>AngleEgl → Wgl → [Vulkan] → Software"]
    Route -->|"Linux X11"| X11Order["X11PresenterFactory<br/>Egl → Glx → [Vulkan] → Software"]
    Route -->|"Linux 原生 Wayland<br/>(PreferWayland=true)"| WlOrder["WaylandWindow<br/>WaylandEgl → WaylandShm → Software"]

    WinOrder --> Loop["BackendFallbackSelector<br/>遍历候选后端并校验 GpuDriverBlacklist"]
    X11Order --> Loop
    WlOrder --> WlReady["绑定 32 个 wl_interface<br/>启用 wl_surface::frame 节拍"]

    Loop -->|"真硬件 GPU 通过"| GpuActive["GPU ISurfacePresenter + Skia GRContext<br/>持久 GPU 离屏保留层"]
    Loop -->|"Vulkan 探测不可用或黑名单拦截"| Loop
    Loop -->|"全部 GPU 不可用"| CpuFallback["零拷贝 CPU 软件呈现器<br/>(Win32 DIBSection / X11 XPutImage)"]

    GpuActive -->|"运行期 TDR / EGL_CONTEXT_LOST<br/>glGetGraphicsResetStatusARB"| Heal{"10s 窗口内<br/>重建次数 ≤ 3?"}
    Heal -->|"原位重建成功"| GpuActive
    Heal -->|"不可恢复 (UnrecoverableDeviceLoss)"| Recover["Win32/X11PresenterFactory.RecoverPresenter<br/>透明切换 Software 并写入 Diagnostics"]
    Recover --> CpuFallback
```

---

## 2. Windows 后端：`MacUI.Sharp.Win32`

Series 0.7（`V0.7-RC2` / `V0.7-RC4`）对 `MacUI.Sharp.Win32` 进行了原生交互、高精度输入、自愈式图形渲染API 与系统外壳集成的全面深化。

### 2.1 原生无边框窗口、Win11 贴靠布局、尺寸上限与任务栏提醒

`Win32Window` 直接注册原生窗口类并精细处理 DWM 与非客户区消息，同时实现 `IAdvancedWindowCapability`、`IWindowSizeConstraintsCapability`、`IWindowAttentionCapability` 与 `IWindowTitleBarThemeCapability`：

- **无边框自绘与工作区最大化（`WM_NCCALCSIZE`）**：当 `MacWindowOptions.BorderlessCustomChrome = true` 且 `wParam != 0` 时移除默认边框，并在最大化状态下按显示器工作区（`MONITORINFO.rcWork`）补偿边界，防止窗口溢出任务栏或副屏；配合 `DwmExtendFrameIntoClientArea`、暗色标题栏属性与 Windows 11 系统圆角保留原生 DWM 阴影与动画。
- **Windows 11 贴靠布局（`MacHitTestResult.MaximizeButton` → `HTMAXBUTTON`）**：
  - `WM_NCHITTEST` 将屏幕坐标换算为客户区 DIP 回调 `IPlatformWindow.HitTestCallback`：边缘 6–8 DIP 返回八向缩放码（`HTLEFT` / `HTRIGHT` / `HTTOP` / `HTBOTTOM` 及四角），标题栏空白返回 `HTCAPTION`，普通控件返回 `HTCLIENT`。
  - 当命中自绘最大化/缩放按钮时返回 **`MacHitTestResult.MaximizeButton`** 并映射为 Win32 **`HTMAXBUTTON`**；`Win32Window` 同步处理 `WM_NCMOUSEMOVE`、`WM_NCMOUSELEAVE`、`WM_NCLBUTTONDOWN` 与 `WM_NCLBUTTONUP`，使鼠标悬停于交通灯缩放按钮时原生弹出 **Windows 11 Snap Layouts** 贴靠布局面板，同时完整保持悬停态视觉反馈与单击切换最大化行为。
- **动态最大窗口尺寸约束（`IWindowSizeConstraintsCapability`）**：在 `WM_GETMINMAXINFO` 中将 `MaxWidth` / `MaxHeight`（逻辑 DIP，`0` 表示不限制）按当前 DPI 换算为物理像素写入 `MINMAXINFO.ptMaxTrackSize`，与 `MinWidth` / `MinHeight` 共同精确约束窗口缩放边界，并支持运行期动态修改。
- **任务栏闪烁与叠加角标（`IWindowAttentionCapability` & `TaskbarButtonCreated`）**：
  - `FlashWindow(MacWindowFlashMode, count)` 调用 `FlashWindowEx` 支持标题栏、任务栏或持续至切回前台（`UntilForeground`）的原生提醒闪烁；
  - `SetTaskbarOverlayIcon(badgeIcon, description)` 与 `SetTaskbarProgress` 通过 NativeAOT 安全的手动 COM vtable 调用 **`ITaskbarList3::SetOverlayIcon`（vtable slot 18）**、设置进度态与进度值，并自动封送至 UI STA 线程；
  - 监听 `RegisterWindowMessageW("TaskbarButtonCreated")` 系统广播，在 `explorer.exe` 重启后自动释放旧 COM 指针、重建 `ITaskbarList3` 并无感恢复先前设置的任务栏进度条与叠加角标。
- **窗口拖动与全特性控制**：`BeginWindowDrag` 通过 `ReleaseCapture()` + `SendMessage(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, 0)` 平滑移交原生窗口移动；完整支持 `OwnerHandle` / `IsModal`（`EnableWindow`）、`TopMost`、`ShowInTaskbar`、`WindowOpacity`（`WS_EX_LAYERED`）、`ClickThrough`（`WS_EX_TRANSPARENT`）、`SetFullscreen`、`SetWindowIcon` 与 `SetBackdrop`（Windows 11 `Mica` / `MicaAlt` / `Tabbed` / `Acrylic`）。

### 2.2 Per-Monitor V2 高 DPI、Win 8.1+ `GetDpiForMonitor` 与混合 DPI 独立弹窗

- **多层级 DPI 感知**：启用 `MacPlatformOptions.EnablePerMonitorDpi = true` 时，启动即调用 `SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)`；单窗 DPI 探测按 `GetDpiForWindow` → **Windows 8.1+ `shcore!GetDpiForMonitor`** → `GetDpiForSystem` → GDI `GetDeviceCaps(LOGPIXELSX)` 逐级回退，并在 `WM_DPICHANGED` 时按系统建议 `RECT` 同步重建高分帧缓冲。
- **多屏拓扑发现（`Win32ScreenProvider`）**：实现 `IMacScreenProvider`，通过 `EnumDisplayMonitors`（`.NET 8+` 使用 `[UnmanagedCallersOnly]` 零分配本机回调）、`GetMonitorInfoW(MONITORINFOEXW)`、`shcore!GetDpiForMonitor` 与 `EnumDisplaySettingsExW` 返回每台显示器的物理边界、工作区、精确 DPI 缩放比与原生刷新率。
- **混合 DPI 原生独立浮层（`Win32OsPopupWindow`）**：实现 `IOsPopupWindow`（`IOsPopupHostCapability`），采用 `WS_POPUP` + `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED` 配合 `UpdateLayeredWindow`（`ULW_ALPHA` 预乘 BGRA）渲染菜单、下拉框与工具提示；在混搭 100% / 150% / 200% 多屏之间跨越锚点时依据 `GetDpiForMonitor` 精确计算物理坐标与尺寸，保持真透明投影不裁切、不抢焦点。

### 2.3 高精度触控板滚轮（Sub-120）与系统滚动行数同步

`Win32Window.ComputeWin32WheelScroll` 完整区分传统棘轮鼠标与 Windows Precision Touchpad / 高分辨率滚轮：

- 对绝对值小于 `WHEEL_DELTA`（`120`）的细粒度 `WM_MOUSEWHEEL` / `WM_MOUSEHWHEEL` 增量执行按比例浮点缩放，并标记 `MacScrollEventArgs.IsPrecisionTouchpad = true`，实现与原生应用一致的丝滑惯性与逐像素微调滚动；
- 自动读取并缓存 `SystemParametersInfoW(SPI_GETWHEELSCROLLLINES)` 与 `SPI_GETWHEELSCROLLCHARS`（含整页滚动 `WHEEL_PAGESCROLL`），实时遵循用户在 Windows 控制面板中设置的滚动步幅。

### 2.4 Windows 呈现器优先级与自愈式图形渲染API 恢复

`Win32PresenterFactory.GetDefaultOrder(MacPlatformOptions)` 的默认选择与回退策略如下：

| 场景 | 默认尝试顺序 | 说明 |
| :--- | :--- | :--- |
| 默认配置（`EnableVulkan = false`） | `AngleEgl` → `Wgl` → `Software` | 首选 ANGLE（EGL → Direct3D 11），规避 Windows 厂商 OpenGL 驱动碎片化 |
| 开启 Vulkan（`EnableVulkan = true`） | `AngleEgl` → `Wgl` → `Vulkan` → `Software` | 在 ANGLE 与 WGL 均失败后探测 `vulkan-1.dll` |
| 自定义 `PreferredBackends` | 按指定顺序去重执行，末尾自动保留 `Software` 兜底 | 适合强制软渲染或回归测试特定后端 |

各呈现器与自愈恢复机制：

- **ANGLE EGL（`Win32AngleEglPresenter`）**：通过 `Avalonia.Angle.Windows.Natives` 随包分发的 `av_libGLESv2.dll`（`.NET 4.8` 输出目录自动部署至 `x64\av_libglesv2.dll`）将 OpenGL ES 3/2 翻译为 **Direct3D 11**（可选 `EGL_DIRECT_COMPOSITION_ANGLE` 支持 DirectComposition），绑定 Skia `GRContext` 与持久 GPU 离屏保留层。
  - **自愈恢复**：实时监控 **`EGL_CONTEXT_LOST`（`0x300E`）**、表面错误与底层 DXGI / D3D11 设备重置（TDR 超时、休眠唤醒、RDP 会话重连、驱动热更新），自动销毁失效表面与 `GRContext` 并在 **10 秒 / 最多 3 次** 的有界预算内原位重建；触发 `DeviceLossRecovered` 或 `UnrecoverableDeviceLoss`。
- **原生 WGL（`Win32WglPresenter`）**：使用 `opengl32.dll` / `gdi32.dll` 创建双缓冲 OpenGL 上下文并校验 `GpuDriverBlacklist`（拦截 `Microsoft Basic Render Driver`）。
  - **自愈恢复**：在帧首/提交阶段检测 **`glGetGraphicsResetStatusARB`** / `glGetGraphicsResetStatus`（`GL_GUILTY_CONTEXT_RESET_ARB`、`GL_INNOCENT_CONTEXT_RESET_ARB`、`GL_UNKNOWN_CONTEXT_RESET_ARB`）以及 `wglMakeCurrent` / `SwapBuffers` 失败，同样按 10 秒 / 3 次预算执行原位上下文重建，不可恢复时上报 `UnrecoverableDeviceLoss`。
- **统一恢复协调器（`Win32PresenterFactory.RecoverPresenter`）**：当 ANGLE 或 WGL 报告不可恢复设备丢失时，`Win32Window` 调用 `Win32PresenterFactory.RecoverPresenter`，按策略重探后端或直接经由 `CreateSoftwareFallbackWithDiagnostics` 切换至零拷贝软件 DIB 呈现器，维持画面连续绘制与诊断信息完整可观测。
- **Vulkan 探测与桥接（`Win32VulkanProbe` / `Win32VulkanPresenter`）**：动态加载 `vulkan-1.dll` 校验 `vkCreateInstance`、`vkEnumeratePhysicalDevices`、黑名单与 `vkCreateWin32SurfaceKHR` 导出，不支持时无缝回退。
- **GDI `DIBSection` 零拷贝软件兜底（`Win32SoftwarePresenter`）**：使用 `CreateDIBSection` 分配 32 位 BGRA 共享内存并包装为 `SKSurface`，实现 `IDirtyRectPresentCapability` 仅对脏矩形区域执行局部 `BitBlt` 提交，100% 兼容 RDP、Server Core 与无显卡虚拟机。

### 2.5 增强型 `Imm32` 中文 / CJK 输入法

`Win32Window` 实现了 `IImeCompositionCapability` 与 `IImeCompositionRefreshCapability`，全面增强中文、日文、韩文就地输入与候选窗跟随体验：

1. **光标锚点与组合字体同步**：`MacWindowRoot.SyncImeCaretRect()` 下发 DIP 光标矩形，经 `Win32ImeHelper.ComputePhysicalCaretRect` 换算为物理像素后，调用 `ImmSetCompositionWindow`（`CFS_POINT`）、`ImmSetCandidateWindow`（优先 `CFS_EXCLUDE` 避开当前行高，失败回退 `CFS_CANDIDATEPOS`）以及 **`ImmSetCompositionFontW`**（写入匹配行高与 ClearType 质量的 `LOGFONTW`）。
2. **分句属性与下划线样式解析（`GCS_COMPATTR` & `GCS_COMPCLAUSE`）**：处理 `WM_IME_COMPOSITION` 时除读取 `GCS_COMPSTR`、`GCS_CURSORPOS` 与 `GCS_RESULTSTR` 外，还完整解析 `GCS_COMPATTR` 属性字节与 `GCS_COMPCLAUSE` 字节边界，映射为 `MacImeCompositionEventArgs.Clauses`（`MacImeClauseSpan` / `MacImeClauseAttribute`：`Input`、`TargetConverted`、`Converted`、`TargetNotConverted`、`InputError`），使输入框精确绘制当前转换分句高亮与未转换下划线。
3. **现代输入法字符位置反查（`WM_IME_REQUEST` / `IMR_QUERYCHARPOSITION`）**：响应系统输入法发送的 `WM_IME_REQUEST`（`wParam == IMR_QUERYCHARPOSITION`），填充屏幕坐标系的 `IMECHARPOSITION` 字符基点、行高与文档边界矩形，确保微软拼音、搜狗、微信、日文/韩文 TSF 输入法候选框与表情面板精准定位；同时对四字节 Emoji 代理对提供完整 `WM_CHAR` 拼装支持。

### 2.6 Vista+ NativeAOT COM 文件对话框、富格式 OLE 拖放与高可靠剪贴板

- **Vista+ NativeAOT 安全 COM 文件对话框（`Win32FileDialogProvider`）**：
  - 优先激活 Vista+ 现代 COM **`IFileOpenDialog`**（支持单选、多选 `FOS_ALLOWMULTISELECT` 及文件夹选择 `FOS_PICKFOLDERS`）与 **`IFileSaveDialog`**（支持 `COMDLG_FILTERSPEC` 过滤器、`SHCreateItemFromParsingName` 初始目录与覆盖提示）；
  - 全程采用**零反射、无动态代理的手动 COM vtable 分发**与自动 STA 公寓线程封送，在 `.NET 4.8` 与 `.NET 8–11` `PublishAot=true` 下零警告运行；仅在 COM 激活失败时静默回退至传统 `comdlg32.dll`（`GetOpenFileNameW` / `GetSaveFileNameW`）与 `shell32.dll`（`SHBrowseForFolderW`）。
- **富格式 OLE 双向拖放（`Win32OleDragDrop` / `IOsDragDropCapability`）**：
  - 实现原生 OLE `IDropTarget` 入站实时悬停反馈（`OsDragEntered` / `OsDragOver` / `OsDragLeft` / `OsDropped`）与 `DoDragDrop` 出站跨进程拖放，通过 `Win32OleDropData` 完整交换 `CF_HDROP` 文件、`CF_UNICODETEXT` 文本、`"HTML Format"`（`CF_HTML`）、`"Rich Text Format"`（RTF）、`"PNG"` / `CF_DIB` / `CF_DIBV5` 图像及自定义注册格式（同时保留 `WM_DROPFILES` 兼容兜底）。
- **富格式防锁剪贴板（`Win32Clipboard` / `IRichClipboard`）**：
  - 支持 `CF_UNICODETEXT`、`CF_HTML`（`"HTML Format"`）、RTF（`"Rich Text Format"`）、PNG + 32 位 `CF_DIB`/`CF_DIBV5` 图像、`CF_HDROP` 文件列表及自定义格式；
  - 内置 **`OpenClipboard` 有界退避重试机制**（最多 6 次，`1 / 2 / 4 / 8 / 12 ms` 递增退避），有效规避 Windows 剪贴板历史、远程桌面或第三方剪贴板管理工具造成的瞬时锁竞争失败。

### 2.7 `NOTIFYICON_VERSION_4` 高分屏托盘、高对比度与 DWM 强调色探测

- **高分屏系统托盘（`Win32TrayIcon`）**：
  - 升级至 **`Shell_NotifyIconW` + `NOTIFYICON_VERSION_4`**，采用隐藏顶层 `WS_POPUP` 回调窗口以接收 **`TaskbarCreated`**（Explorer 重启自动恢复图标）及显示/DPI 变更通知；
  - 按当前系统/显示器 DPI 自动缩放构造高清 `HICON`（支持 `SetIcon(MacImageSource)` 与 `SetIconFromFile`），严格封送至 UI 线程执行；
  - 右键菜单基于目标显示器工作区执行**防溢出边界裁剪（Work-Area Clamping）**，避免 `TrackPopupMenuEx` 菜单被任务栏遮挡或越出屏幕；`ShowNotification` 通过 `NIF_INFO` 发送原生系统通知。
- **系统主题、高对比度与 DWM 强调色（`Win32SystemThemeProvider`）**：
  - 通过 `advapi32.dll!RegGetValueW` 与 `RegNotifyChangeKeyValue` 实时监控 `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` 深浅色切换；
  - 新增 Windows **高对比度模式探测**（`SystemParametersInfoW(SPI_GETHIGHCONTRAST)` / `HCF_HIGHCONTRASTON`：`IsHighContrastEnabled()`）；
  - 新增 **DWM 系统强调色探测**（`dwmapi.dll!DwmGetColorizationColor`：`QuerySystemAccentColor()`），并通过感知 HSL 映射函数 `MapWindowsAccentToMacAccent` 自动匹配至最接近的 `MacAccentColor`。
- **神奇最小化、高刷按需休眠、原生嵌入与 UIA 无障碍**：
  - **`Win32GenieAnimator`**：通过 `SHAppBarMessage(ABM_GETTASKBARPOS)` 定位任务栏槽位、临时置位 `DWMWA_TRANSITIONS_FORCEDISABLED` 抑制双动画叠影，并以 `WS_EX_LAYERED` + `UpdateLayeredWindow` 以 60–120 FPS 呈现预乘 BGRA 神奇最小化/还原过渡。
  - **高刷适配与事件驱动休眠**：实现 `IPerformanceWindowCapability`，支持 `AutoVSync` / `FixedCap`（`15–10000` FPS）/ `Unlimited`（动态切换 `eglSwapInterval(0)` / `wglSwapIntervalEXT(0)`）、`MacPerformanceMode` 显存治理（`96 / 48 / 24 MB`）与 `PurgeIdleResources()`；静止空闲时调用 **`MsgWaitForMultipleObjects`** 进入内核级 0% CPU 休眠。
  - **原生子控件与 UIA**：`Win32NativeChildHost` 以 `WS_CHILD | WS_CLIPSIBLINGS` 挂载 WebView2 / VLC 等原生 `HWND`；`Win32AccessibilityProvider` 实现 `IRawElementProviderSimple` / `Fragment` / `FragmentRoot` 及 `IMacAccessibilityActionProvider`（Invoke / Toggle / Value / RangeValue），对接 Windows 旁白与辅助工具。

---

## 3. Linux X11 深度交互后端：`MacUI.Sharp.Linux`（X11）

Series 0.7（`V0.7-RC3` / `V0.7-RC4`）全面打通了 Linux X11 桌面从高精度输入、安全多语言输入法、双向 Xdnd v5 到现代 GLX 自愈恢复、完整 ICCCM 剪贴板与 D-Bus 系统服务的生产级链路。

### 3.1 无边框窗口、`_NET_WM_PING` 保活、模态宿主拦截与桌面能力

`X11Window` 直接通过 P/Invoke 调用 `libX11.so.6`：

- **32 位 ARGB 透明视觉与无边框协议**：优先通过 `XMatchVisualInfo(..., 32, TrueColor)` 与独立 `Colormap` 创建支持每像素透明的窗口（无合成器时降级 24 位 Visual）；写入 `_MOTIF_WM_HINTS`（`decorations = 0`）去除原生边框，通过 EWMH `_NET_WM_MOVERESIZE`、`WM_DELETE_WINDOW`、`_NET_WM_STATE`（最大化/全屏/置顶/跳过任务栏）、`_NET_WM_ICON` 与 KDE/KWin 模糊背景属性实现完整窗口集成。
- **`_NET_WM_PING` 合成器保活**：原生拦截并向根窗口回显 EWMH `_NET_WM_PING` `ClientMessage`（即便在打开原生模态文件对话框期间亦持续响应），避免 Mutter / KWin / Xfwm4 误判长耗时界面为“程序无响应”。
- **进程内模态宿主拦截**：除设置 EWMH `_NET_WM_STATE_MODAL` 与 `WM_TRANSIENT_FOR` 外，`X11Window` 在进程内维护按宿主句柄索引的模态子窗栈（`HasActiveModalChild`），当模态子窗活跃时精确拦截宿主窗口的指针与键盘输入，并自动将焦点导回最顶层模态子窗。
- **窗口能力齐平**：实现 `IWindowSizeConstraintsCapability`（将 `MaxWidth` / `MaxHeight` 写入 `WM_NORMAL_HINTS` 的 `PMaxSize` 标志位）与 `IWindowAttentionCapability`（通过 `_NET_WM_STATE_DEMANDS_ATTENTION` 在面板/任务栏触发原生高亮提醒）。

### 3.2 高精度滚动、HiDPI 主题光标、Group-0 快捷键与固定参数安全 XIM

- **XInput2 2.2+ 平滑滚动（`X11SmoothScrollTracker`）**：通过 `libXi.so.6`（`XQueryExtension("XInputExtension")`、`XIQueryVersion`、`XIQueryDevice`）枚举 `XIScrollClass` 与 `XITouchClass` 滚动评估器；在窗口焦点切换、指针进入与设备热插拔边界重置干净基线、滤除断连跳变尖峰，将原始评估器增量归一化为符合 X11 Button 4/5/6/7 符号约定的浮点滚动格数，并准确标记触控板手势（`IsPrecisionTouchpad`）。
- **`libXcursor.so.1` 高分屏主题光标（`X11CursorThemeHelper`）**：依据窗口 DPI 缩放比从 24 px 基准计算物理像素尺寸（钳制至 `[16..96]` px），调用 `XcursorSetDefaultSize` + `XcursorLibraryLoadCursor` 按 freedesktop 主题回退名称链加载高清系统主题光标；缺失 `libXcursor.so.1` 时自动回退至 `XCreateFontCursor`。
- **非拉丁布局 Group-0 拉丁快捷键（`X11KeyboardLayoutHelper`）**：当用户处于俄语（西里尔）、阿拉伯语、希腊语、希伯来语或中文输入布局且按下 `Ctrl` / `Meta` 组合键时，若当前布局键符非 ASCII 字母/数字，自动通过 `XkbKeycodeToKeysym(display, keycode, group: 0, level: 0)` 查询 XKB Group-0 基础拉丁键位，并最终回退至标准 Linux evdev/X11 硬件键码映射（`MapHardwareKeycodeToLatinKeysym`），在完整保留 QWERTY / AZERTY / QWERTZ / Dvorak / Colemak 拉丁布局的同时确保 `Ctrl+C` / `Ctrl+V` / `Ctrl+Z` / `Ctrl+A` 始终可用。
- **规范化本地化与固定参数安全 XIM**：
  1. 初始化阶段调用 **`setlocale(LC_CTYPE, "")`** 与 `XSetLocaleModifiers("")`（无运行中 IM 守护进程时安全降级至 `@im=none`）；
  2. 在 `LinuxPlatformHost` X11 主事件循环**顶层优先调用 `XFilterEvent(ref ev, IntPtr.Zero)`**，先于窗口事件分发将按键交由 Fcitx5 / IBus 处理预编辑与候选框，并将 `XNFilterEvents` 掩码并入 `XSelectInput`；
  3. 优先创建 `XIMPreeditPosition`（同步 `XNSpotLocation` 与 `XNFontSet`）输入上下文，不支持时降级至 `XIMPreeditNothing`，并通过 `Xutf8LookupString`（支持 `XBufferOverflow` 自动扩容）无损读取 UTF-8 中文/CJK/Emoji 提交文本；
  4. 对 `XCreateIC`、`XSetICValues`、`XGetICValues` 与 `XVaCreateNestedList` 全部采用**固定参数非变参 P/Invoke 封装**，彻底消除跨 x86_64 / ARM64 Linux 变参 C-ABI 栈损坏风险。

### 3.3 现代 GLX / EGL 呈现器与自愈式上下文恢复

`X11PresenterFactory.GetDefaultOrder(MacPlatformOptions)` 默认采用 **`Egl` → `Glx` → `[Vulkan]` → `Software`** 顺序：

- **EGL（`X11GlxEglPresenter` / `RenderBackendType.Egl`）**：动态绑定 `libEGL.so.1` 与 `libGLESv2.so.2` / `libGL.so.1`，采用引用计数共享 `EGLDisplay` 与原生 X11 `VisualID` 匹配，结合 `GpuDriverBlacklist` 自动过滤 `llvmpipe`、`SVGA3D`、`softpipe`。
- **现代 GLX 1.3+（`X11GlxEglPresenter` / `RenderBackendType.Glx`）**：优先使用 **`glXChooseFBConfig`** 与 **`glXCreateContextAttribsARB`**（协商支持 OpenGL 3.3 Robustness 的现代硬件上下文，老旧驱动自动降级至传统 GLX 上下文），支持 `glXSwapIntervalEXT` / `MESA` / `SGI` 动态 VSync 切换与持久 GPU 离屏保留层。
- **自愈式上下文恢复与软件兜底**：持续监测 EGL 错误、`glGetGraphicsResetStatus` 图形重置状态与 Skia `GRContext` 丢失，在 10 秒 / 最多 3 次的有界预算内原位重建；若不可恢复则触发 `UnrecoverableDeviceLoss`，由 **`X11PresenterFactory.RecoverPresenter`** / `CreateSoftwareFallbackWithDiagnostics` 平滑切换至零拷贝 **`X11SoftwarePresenter`**（BGRA32 `XCreateImage` / `XPutImage` + `IDirtyRectPresentCapability` 脏矩形提交），同样提供 `X11VulkanProbe` 探测诊断。

### 3.4 双向 Xdnd v5 拖放、增强型 `X11OsPopupWindow` 与完整 ICCCM `X11Clipboard`

- **双向 Xdnd v5 与 `INCR` 重组（`X11XdndManager`）**：
  - **出站 Xdnd v5 拖放源循环（`StartOutboundDrag`）**：执行 `XGrabPointer` / `XGrabKeyboard`、递归遍历窗口树探测 `XdndAware` / `XdndProxy` 目标，完整驱动 `XdndEnter` / `XdndPosition` / `XdndStatus` / `XdndDrop` / `XdndFinished` 跨进程协商；
  - **入站富格式与双向 `INCR`**：支持 `text/uri-list`、UTF-8 文本、`text/html`、`image/png`、`text/rtf` 多格式解析，并实现超 256 KiB 负载的 ICCCM `INCR` 分片传输与重组（128 KiB 出站分块，最高 16 MiB 入站重组）。
- **增强型原生独立弹窗（`X11OsPopupWindow`）**：基于 32 位 ARGB `override_redirect` + `save_under` 窗口实现 `IOsPopupWindow`，以 `SKPixelGeometry.Unknown` 与 `SkiaFontCache.SuppressLcdSubpixel` 消除透明圆角边缘色边；新增**异步 X11 指针捕获（Pointer Grab）**实现点击窗外轻关闭、**`XShape`** 非矩形边界/输入区域裁剪，以及基于 `X11CursorThemeHelper` 的 HiDPI 主题光标。
- **完整 ICCCM 富格式剪贴板（`X11Clipboard` / `IRichClipboard`）**：
  - 同时支持 **`CLIPBOARD`** 与 **`PRIMARY`**（鼠标中键粘贴）选区，完整读写 UTF-8 文本、`text/html`、`text/rtf`、`image/png`、`text/uri-list` 与 `x-special/gnome-copied-files`；
  - 支持双向 ICCCM §2.7.2 **`INCR`** 大负载增量流式传输（阈值 256 KB，读取期间通过 `XPutBackEvent` 保留无关 Xdnd / 属性事件不丢失）；
  - 响应 ICCCM **`TIMESTAMP`** 查询，在窗口关闭时执行 Freedesktop `CLIPBOARD_MANAGER` **`SAVE_TARGETS`** 移交协议保留剪贴板内容，并对同进程读写执行零死锁短路。

### 3.5 D-Bus SNI 托盘、非阻塞 Portal、实时主题、XRandR 逐屏刷新率与无障碍

- **D-Bus SNI 托盘 + `dbusmenu` + XEmbed 回退（`LinuxTrayIcon`）**：
  - 优先通过动态 `libdbus-1.so.3` P/Invoke 实现现代 **`org.kde.StatusNotifierItem`（SNI）** 协议与 **`com.canonical.dbusmenu`** 菜单导出（完整支持 KDE Plasma、GNOME AppIndicator、Waybar、XFCE、LXQt，同时原生兼容 Wayland 与 X11 会话，提供 48 px HiDPI `IconPixmap`、`ToolTip`、`Activate` / `ContextMenu` 回调与 `org.kde.StatusNotifierWatcher` `NameOwnerChanged` 重注册监听）；
  - 当桌面仅提供经典托盘时自动回退至 X11 **`_NET_SYSTEM_TRAY_S{n}` XEmbed**（Skia + `XPutImage` 图标与弹出菜单）；通知自动转发 `notify-send`，且 `IsSupported` 仅在真实存在 SNI Watcher 或 XEmbed 宿主时返回 `true`。
- **非阻塞 XDG Portal 文件对话框（`LinuxFileDialogProvider`）**：
  - 优先调用 XDG Desktop Portal（`org.freedesktop.portal.FileChooser` via `gdbus`，在 Flatpak / Snap 沙箱中自动首选）；等待异步响应期间以 ~16 ms 切片回调 **`PortalWaitPumpCallback`**（绑定至 `LinuxPlatformHost.PumpEventsDuringModalDialog`），持续泵送 X11 `_NET_WM_PING` 保活、重绘与 Wayland 协议事件，彻底消除窗口假死；
  - 不可用时零 Shell 注入回退至 `zenity`（自动探测 Zenity 3.x `--confirm-overwrite` 与 Zenity 4.0+ 差异）或 `kdialog`。
- **D-Bus `SettingChanged` 实时主题与 KDE `kdeglobals`（`LinuxSystemThemeProvider`）**：
  - 按序综合探测 XDG Desktop Portal `org.freedesktop.appearance` `color-scheme`、GNOME `gsettings`、**KDE Plasma `kdeglobals`**（解析 `[Colors:Window]` Rec.709 亮度与 `[General]` `ColorScheme`）与 `GTK_THEME`；
  - 使用进程级单例引用计数监听器，通过 `dbus-monitor` 订阅实时 **`SettingChanged`** 推送信号并辅以 2.5 秒无缝轮询兜底，全部回调安全封送至 UI 线程。
- **XRandR 逐屏刷新率与热插拔（`X11ScreenProvider`）**：
  - 查询 XRandR 1.5 逻辑显示器列表、`XRRGetScreenResourcesCurrent` 逐输出活动 CRTC 模式时钟（`ComputeModeRefreshRateHz` 处理 `RR_DoubleScan` / `RR_Interlace`，钳制 `[24..1000]` Hz）与 EWMH `_NET_WORKAREA`；
  - 监听 XRandR `RRScreenChangeNotify`（调用 `XRRUpdateConfiguration` 并触发 `X11ScreenProvider.ScreensChanged`），实时更新多屏拓扑与高刷节拍。
- **神奇最小化、原生嵌入与 AT-SPI2**：`X11GenieAnimator` 基于 32 位 ARGB `override_redirect` 叠加窗提供 Genie / Scale 动画（无合成器时安全降级）；`X11NativeChildHost` 通过 `XReparentWindow` / `XMoveResizeWindow` 嵌入原生子窗；`LinuxAccessibilityBridge` 将 `IMacAccessibilityProvider` 语义树桥接至 AT-SPI2 D-Bus。

---

## 4. Linux 原生 Wayland 生产级协议栈：`MacUI.Sharp.Linux`（Wayland）

Series 0.7（`V0.7-RC1` / `V0.7-RC4`）将原生 Wayland 宿主（`WaylandWindow`）全面升级为可直接投入生产使用的完整协议栈。通过 `MacPlatformOptions.PreferWayland = true` 或 `MacApp.Create().PreferWayland()`（亦支持 `MacDesktopApp.Create()`）启用；在缺少 `WAYLAND_DISPLAY` 或合成器不可用时自动无缝回退至 X11/XWayland。

### 4.1 32 个 `wl_interface` 线协议描述符与零 C 封装 NativeAOT 互操作

`WaylandNative` 直接动态加载 `libwayland-client.so.0`、`libwayland-egl.so.1`、`libwayland-cursor.so.0` 与 `libxkbcommon.so.0`，在纯 C# 中构建并管理 **32 个非托管 C-ABI `wl_interface` 协议描述符**（优先解析 `libwayland-client` 核心符号，扩展协议原地构造并由 `WaylandNative.TryValidateAllProtocolInterfaces(out int interfaceCount)` 自检验证；`.NET 8+` 回调采用 `[UnmanagedCallersOnly]`，`.NET 4.8` 采用 GC 固定 `Cdecl` 委托）：

| 协议分组 | 包含的 `wl_interface` 描述符（共 32 个） | 核心职责 |
| :--- | :--- | :--- |
| 核心合成与缓冲（10） | `wl_callback`、`wl_output`、`wl_region`、`wl_touch`、`wl_registry`、`wl_compositor`、`wl_surface`、`wl_shm`、`wl_shm_pool`、`wl_buffer` | 表面提交、帧回调、输出拓扑、共享内存帧缓冲 |
| 输入座席（3） | `wl_seat`、`wl_pointer`、`wl_keyboard` | 指针、高精度滚轮、XKB 键盘与焦点状态 |
| 剪贴板与拖放（4） | `wl_data_device_manager`、`wl_data_device`、`wl_data_source`、`wl_data_offer` | 跨应用剪贴板读写与 `text/uri-list` 文件拖放 |
| XDG 窗口壳（5） | `xdg_wm_base`、`xdg_surface`、`xdg_toplevel`、`xdg_positioner`、`xdg_popup` | 顶层无边框窗口、最大化/全屏/拖拽缩放与原生弹窗 |
| 分数倍缩放与视口（4） | `wp_fractional_scale_manager_v1`、`wp_fractional_scale_v1`、`wp_viewporter`、`wp_viewport` | 125% / 150% / 175% 任意分数倍 HiDPI 清晰渲染 |
| 协议原生光标（2） | `wp_cursor_shape_manager_v1`、`wp_cursor_shape_device_v1` | 合成器原生主题光标形态请求 |
| 原生输入法（2） | `zwp_text_input_manager_v3`、`zwp_text_input_v3` | Wayland 双缓冲 CJK IME 预编辑与光标跟随 |
| Portal 句柄导出（2） | `zxdg_exporter_v2`、`zxdg_exported_v2` | 导出 `"wayland:<handle>"` 供 XDG Portal 模态父窗绑定 |

### 4.2 合成器驱动帧同步（`wl_surface::frame` + `eglSwapInterval(0)`）

`WaylandWindow` 同时支持 **`RenderBackendType.WaylandEgl`**（`libwayland-egl.so.1` + `EGL_PLATFORM_WAYLAND_KHR` + Skia GPU 持久保留层）与 **`RenderBackendType.WaylandShm`**（双/三缓冲预乘 `WL_SHM_FORMAT_ARGB8888` 共享内存），并在无头单元测试环境中安全降级至离线 `Software` 模式：

- **非阻塞交换 + 合成器节拍**：在 Wayland EGL 路径上显式强制 **`eglSwapInterval(0)`**，彻底避免 `eglSwapBuffers` 在最小化/遮挡窗口上阻塞线程、饿死多窗事件循环或输入派发；
- **异步 `wl_surface::frame` 回调**：每次提交前挂接 `wl_surface::frame`（`wl_callback`），等待合成器在真实扫描周期发出 `wl_callback::done` 后再推进下一动画帧，与 `IPerformanceWindowCapability` / `RenderOnDemand` 深度协同，兼顾零撕裂低延迟与静止零功耗休眠。

### 4.3 `wl_output` v4、分数倍 HiDPI 缩放与 `WaylandScreenProvider`

- **`WaylandOutputManager`（`wl_output` v1–v4）**：完整解析显示器全局坐标、物理像素模式、毫赫兹刷新率、整数缩放因子以及 v4 新增的逻辑接口名（`wl_output::name`）与可读描述（`wl_output::description`），生成不可变 `WaylandOutputInfo` 快照。
- **`wp_fractional_scale_manager_v1` + `wp_viewporter`**：接收 `wp_fractional_scale_v1::preferred_scale`（1/120 定点分母，如 `150/120 = 1.25x`、`180/120 = 1.5x`，经 `WaylandProtocolExtensions.FractionalScaleToFloat` 归一化并钳制至 `[0.5, 8.0]`），同时将 `wl_surface` 的 `buffer_scale` 设为 `1` 并通过 `wp_viewport::set_destination` 映射逻辑尺寸，确保 Skia 渲染API 按精确物理像素光栅化，彻底消除 125% / 150% / 175% 缩放下的合成器拉伸模糊。
- **`WaylandScreenProvider`**：实现 `IMacScreenProvider`，依据 `wl_surface::enter` / `leave` 维护窗口与 `wl_output` 全局 ID 的绑定关系（`AssociateWindowOutput` / `DisassociateWindow`），并在 `LinuxPlatformHost` 中与 `X11ScreenProvider` 组合为 `CompositeLinuxScreenProvider`，使 `MacScreen.AllScreens` / `FromWindow` / `FromPoint` 在原生 Wayland 与 X11 下行为完全一致。

### 4.4 光标、原生弹窗、剪贴板/拖放、IME、Portal 导出与高精度键鼠协议

- **原生光标管理（`WaylandCursorManager`）**：优先绑定 **`wp_cursor_shape_manager_v1`** / `wp_cursor_shape_device_v1`（`"wp-cursor-shape-v1"` 后端）直接向合成器下发标准光标枚举；若合成器未暴露该扩展，按需懒加载 **`libwayland-cursor.so.0`**（`wl_cursor_theme` + 专用光标 `wl_surface` + `wl_pointer::set_cursor` 与 DPI 缩放缓冲）作为透明回退。
- **OS 级原生弹窗（`WaylandOsPopupWindow`）**：实现 `IOsPopupWindow`（`IOsPopupHostCapability`），基于 **`xdg_popup`** 与 **`xdg_positioner`** 声明锚点、对齐重力及完整约束调整位掩码（`slide_x | slide_y | flip_x | flip_y | resize_x | resize_y`），支持席位抓取（Grab）、`xdg_popup::repositioned` / `done` 轻关闭，并以双/三缓冲预乘 ARGB8888 `wl_shm` 渲染无裁切透明浮层。
- **原生剪贴板与文件拖放（`WaylandClipboardAndDnd`）**：基于 **`wl_data_device_manager`**（v3）实现 `IMacClipboard` 与入站文件拖放；同进程自持选区零死锁直接返回，外部粘贴采用非阻塞 POSIX 管道（`pipe` + `fcntl(O_NONBLOCK)` + `poll`，500 ms 超时与 8 MiB 上限）防止 UI 线程卡死，拖放完整解码 RFC 2483/8089 **`text/uri-list`** 触发 `FilesDropped`。
- **原生 Wayland 输入法（`WaylandTextInputManager`）**：实现 **`zwp_text_input_v3`**（`enable` / `disable` / `set_surrounding_text` / `set_cursor_rectangle` / `commit`），严格遵循协议双缓冲语义在 **`zwp_text_input_v3::done`** 原子提交预编辑、提交串与删除周围文本，并通过 `WaylandProtocolExtensions` 完成 UTF-8 字节偏移与 C# UTF-16 字符索引的精确互转，原生兼容 Fcitx5 与 IBus。
- **XDG Portal 父窗口句柄导出（`WaylandForeignExporter`）**：绑定 **`zxdg_exporter_v2`** 导出 `wl_surface` 顶层句柄并写入线程安全的全局注册表，格式化为标准 **`"wayland:<handle>"`** 供 `LinuxFileDialogProvider` 传入 XDG Desktop Portal `parent_window`，使系统文件对话框正确居中并模态依附于 Wayland 主窗。
- **定时器按键重复、安全 XKB 键映射、死键组合与 `axis_value120` 精密滚轮**：
  - **`WaylandKeyRepeatController`**：根据合成器 `wl_keyboard::repeat_info`（速率 `[0..120]` 次/秒，延迟 `[0..5000]` ms）执行亚毫秒级浮点节拍累积与单步突发上限控制，自动过滤修饰键，无按键按住时零空闲唤醒；
  - **安全键映射与死键组合**：通过 **`xkb_keymap_new_from_buffer`** 按精确字节长度加载合成器传入的 keymap 内存映射 fd（规避非 NUL 终止缓冲区越界风险），并接入 **`xkb_compose_state`**（`xkb_compose_state_new` / `feed` / `get_status` / `get_utf8` / `get_one_sym`）原生支持欧语重音与多语言死键（Dead Keys）输入；
  - **高精度平滑滚轮（`wl_pointer` v8/v9 `axis_value120`）**：完整支持 `wl_pointer` v8/v9 的 **`axis_value120`**（每标准刻度 120 单位）、`axis_source`（滚轮/触控指尖/连续滚动）与相对方向标志，并结合 `IPointerCaptureLossCapability` 在合成器撤回焦点或指针离开时可靠重置拖拽与按压状态。

---

## 5. 运行时诊断与自动化 CI 实机窗口门禁

### 5.1 运行时后端与自愈回退诊断

应用可在窗口创建后及运行期读取 `IPlatformWindow.ActiveBackend`、`RendererDescription`、`BackendDiagnostics`，以及 `Win32PresenterFactory` / `X11PresenterFactory` 的自愈回退计数器，用于状态栏显示或故障排查日志：

```csharp
var diagnostics = window.BackendDiagnostics;
Console.WriteLine($"当前渲染后端: {diagnostics.SelectedBackend} ({diagnostics.RendererDescription})");

foreach (var attempt in diagnostics.Attempts)
{
    string mark = attempt.Succeeded ? "OK" : "SKIP";
    Console.WriteLine($"  [{mark}] {attempt.Backend}: {attempt.Reason}");
}
```

典型输出（例如在 VMware Linux 虚拟机中触发黑名单安全降级）：

```text
当前渲染后端: Software (X11 XPutImage Software Surface)
  [SKIP] Egl: Renderer 'SVGA3D; build: RELEASE; LLVM;' is blacklisted.
  [SKIP] Glx: Renderer 'SVGA3D; build: RELEASE; LLVM;' is blacklisted.
  [OK] Software: X11 XPutImage Software Surface
```

### 5.2 自动化 CI 实机窗口门禁（`xvfb-run` + 无头 `weston`）

自 Series 0.7（`V0.7-RC4`）起，除常规 5 框架（`net48;net8.0;net9.0;net10.0;net11.0`）零警告构建、xUnit v3 单元测试（含 Windows↔Linux 能力对称性回归测试）、NativeAOT 冒烟（`MacUI.Sharp.AotSmoke`）与 BenchmarkDotNet `--smoke` 外，CI 与 Release 流水线还在真实 Linux 图形合成器会话中执行双路实机窗口冒烟门禁（`--live-smoke-ms`）：

| CI 实机门禁 | 运行环境 | 验证内容 |
| :--- | :--- | :--- |
| **Linux X11 实机窗口冒烟** | `xvfb-run` 虚拟 X11 Server | 真实 `X11Window` 生命周期创建、事件泵与 `_NET_WM_PING` 调度、Skia 渲染API 帧提交及按 `--live-smoke-ms` 优雅退出 |
| **Linux 原生 Wayland 实机窗口冒烟** | 无头 `weston` 合成器（`--wayland`） | 真实 `WaylandWindow` 与 32 个 `wl_interface` 协议握手、`xdg_toplevel` 配置、`wl_surface::frame` 节拍呈现及优雅退出 |

---

## 6. 平台能力对称矩阵（Series 0.7 / `V0.7-RC4`）

MacUI.Sharp 严格聚焦 **Windows（Win32）** 与 **Linux（X11 + 原生 Wayland）** 双桌面生态，Series 0.7 已实现两大平台核心能力高度对称：

| 平台能力 | Windows (`MacUI.Sharp.Win32`) | Linux X11 (`MacUI.Sharp.Linux`) | Linux 原生 Wayland (`MacUI.Sharp.Linux`) |
| :--- | :--- | :--- | :--- |
| **无边框自绘与窗口行为** | ✅ `WM_NCCALCSIZE` / `WM_NCHITTEST` + **Win11 Snap Layouts（`HTMAXBUTTON`）** + Mica/Acrylic | ✅ 32-bit ARGB + `_MOTIF_WM_HINTS` + `_NET_WM_MOVERESIZE` + `_NET_WM_PING` + 模态宿主拦截 | ✅ `xdg_toplevel` 每像素透明 + 服务端/客户端交互拖拽与缩放 |
| **尺寸上限与任务栏提醒** | ✅ `IWindowSizeConstraintsCapability`（`WM_GETMINMAXINFO`）+ `IWindowAttentionCapability`（`FlashWindowEx` / `ITaskbarList3::SetOverlayIcon` + `TaskbarButtonCreated`） | ✅ `IWindowSizeConstraintsCapability`（`WM_NORMAL_HINTS` `PMaxSize`）+ `IWindowAttentionCapability`（`_NET_WM_STATE_DEMANDS_ATTENTION`） | ✅ `xdg_toplevel` 尺寸边界约束 + 统一 `MacWindowManager` 跨平台入口 |
| **DPI 与多显示器拓扑** | ✅ Per-Monitor V2 + Win 8.1+ `GetDpiForMonitor` + `Win32ScreenProvider`（逐屏刷新率） | ✅ `GDK_SCALE` / `Xft.dpi` + `X11ScreenProvider`（XRandR 1.5 逐屏刷新率与热插拔） | ✅ `wl_output` v4 + `wp_fractional_scale_manager_v1` + `wp_viewporter` + `WaylandScreenProvider` |
| **渲染API 与自愈降级** | ✅ `ANGLE (D3D11)` → `WGL` → `[Vulkan 探测]` → `DIBSection`；`EGL_CONTEXT_LOST` / `glGetGraphicsResetStatusARB` 自愈 + `Win32PresenterFactory.RecoverPresenter` | ✅ `EGL` → 现代 `GLX`（`glXChooseFBConfig` / `glXCreateContextAttribsARB`）→ `[Vulkan 探测]` → `XPutImage`；上下文丢失自愈 + `X11PresenterFactory.RecoverPresenter` | ✅ `WaylandEgl` → `WaylandShm`（ARGB8888）；`wl_surface::frame` + `eglSwapInterval(0)` 合成器节拍；不可用自动回退 X11 |
| **OS 独立浮层弹窗** | ✅ `Win32OsPopupWindow`（`WS_EX_LAYERED` + `UpdateLayeredWindow`，混合 DPI 感知） | ✅ `X11OsPopupWindow`（32-bit ARGB + Pointer Grab + `XShape` + HiDPI 光标） | ✅ `WaylandOsPopupWindow`（`xdg_popup` + `xdg_positioner` 翻转/滑动约束 + `wl_shm`） |
| **平滑滚动、光标与键盘** | ✅ Precision Touchpad sub-120 + `SPI_GETWHEELSCROLLLINES` + 原生光标 | ✅ XInput2 2.2+ `X11SmoothScrollTracker` + `libXcursor.so.1`（`X11CursorThemeHelper`）+ Group-0 拉丁快捷键（`X11KeyboardLayoutHelper`） | ✅ `wl_pointer` v8/v9 `axis_value120` + `wp_cursor_shape_manager_v1` / `libwayland-cursor.so.0` + `xkb_keymap_new_from_buffer` + `xkb_compose_state` + `WaylandKeyRepeatController` |
| **中文 / CJK 输入法** | ✅ `Imm32`（`GCS_COMPATTR` / `GCS_COMPCLAUSE` / `IMR_QUERYCHARPOSITION` / `ImmSetCompositionFontW`） | ✅ `setlocale(LC_CTYPE, "")` + 顶层 `XFilterEvent` + 固定参数安全 XIM + `Xutf8LookupString` | ✅ `WaylandTextInputManager`（`zwp_text_input_v3` 双缓冲 `done` 原子提交） |
| **剪贴板与拖放** | ✅ `Win32Clipboard`（`CF_HTML` / RTF / PNG / 重试退避）+ 双向 OLE DnD（`Win32OleDragDrop`） | ✅ ICCCM `X11Clipboard`（`CLIPBOARD` / `PRIMARY` / `INCR` / `TIMESTAMP` / `SAVE_TARGETS`）+ 双向 Xdnd v5 & `INCR`（`X11XdndManager`） | ✅ `WaylandClipboardAndDnd`（`wl_data_device_manager` 非阻塞管道剪贴板 & `text/uri-list` 拖放） |
| **系统文件对话框** | ✅ Vista+ NativeAOT COM `IFileOpenDialog` / `IFileSaveDialog`（`comdlg32` 兜底） | ✅ 非阻塞 XDG Portal（`PortalWaitPumpCallback` 泵送）→ `zenity`（3.x/4.0+）→ `kdialog` | ✅ XDG Portal + `WaylandForeignExporter`（`zxdg_exporter_v2` `"wayland:<handle>"` 父窗绑定） |
| **系统托盘与主题监听** | ✅ `Win32TrayIcon`（`NOTIFYICON_VERSION_4` HiDPI + 工作区裁剪菜单）+ `AppsUseLightTheme` / 高对比度 / DWM 强调色 | ✅ `LinuxTrayIcon`（D-Bus SNI + `com.canonical.dbusmenu` + XEmbed 兜底）+ D-Bus `SettingChanged` / KDE `kdeglobals` / `gsettings` | ✅ `LinuxTrayIcon`（D-Bus SNI + `com.canonical.dbusmenu` 原生工作）+ D-Bus `SettingChanged` / KDE `kdeglobals` |
| **原生嵌入、无障碍与动画** | ✅ `Win32NativeChildHost` + UIA（含 Action Patterns）+ `Win32GenieAnimator` | ✅ `X11NativeChildHost` + AT-SPI2（`LinuxAccessibilityBridge`）+ `X11GenieAnimator` | ✅ AT-SPI2（`LinuxAccessibilityBridge`）+ 无头 `weston` CI 实机窗口门禁 |
| **原生 Vulkan Skia 渲染API** | 🔬 探测与桥接就绪（`Win32VulkanPresenter`，不支持自动回退） | 🔬 探测就绪（`X11VulkanProbe`，不支持自动回退） | 🔬 通过 `WaylandEgl` / `WaylandShm` 主路径提供稳定渲染 |

---

## 延伸阅读

- [核心架构与渲染API](./architecture.md)
- [性能模式、帧率解锁与渲染优化](../usage/performance-and-frame-rate.md)
- [桌面平台、NativeAOT 与脚手架](../usage/v02-platform-and-dx.md)
- [专业控件与神奇最小化效果](../usage/pro-controls-and-genie.md)
- [常见问题与排错手册](../help/faq-and-troubleshooting.md)
