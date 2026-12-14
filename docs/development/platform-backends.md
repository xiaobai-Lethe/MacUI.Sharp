# 平台后端与 GPU 自动降级深度解析

MacUI.Sharp 通过 `IPlatformHost`、`IPlatformWindow` 与 `ISurfacePresenter` 抽象，实现了 Windows 与 Linux 桌面平台的零第三方窗口库（不依赖 WinForms / WPF / GTK / SDL）原生托管宿主，并内置与工业级桌面框架一致的多级 GPU 探测、问题驱动黑名单过滤与 CPU 软件兜底机制。

---

## 1. 通用呈现器降级引擎

所有平台共用 `MacUI.Sharp.Abstractions` 中的三个核心组件来确保渲染API**永远不会因显卡驱动缺失或虚拟化环境崩溃**：

1. **`MacPlatformOptions`**：允许开发者自定义 `PreferredBackends` 候选优先级、是否开启 `EnableVulkan`、是否启用 `EnableDriverBlacklist`（默认 `true`），以及追加业务自定义的 `AdditionalBlacklistedRenderers`。
2. **`GpuDriverBlacklist`**：基于真实桌面踩坑经验（借鉴 Avalonia X11/Win32 稳定性防护），默认拦截以下已知易导致 OpenGL/EGL 渲染异常、花屏或极慢卡顿的软件模拟驱动标识（不区分大小写子串匹配）：
   - `llvmpipe`（Linux VM / 无头环境常见 Mesa CPU OpenGL 实现）
   - `SVGA3D`（VMware 虚拟显卡常见 GL 驱动）
   - `softpipe`（Mesa 旧版软件光栅化器）
   - `Microsoft Basic Render Driver`（Windows RDP / 无 GPU 驱动基础渲染器）
3. **`BackendFallbackSelector.Select<T>`**：顺序遍历候选后端，捕获每一个初始化异常或黑名单拒绝原因，写入结构化的 `BackendAttemptRecord` 诊断列表，最终在 `IPlatformWindow.BackendDiagnostics` 中公开，方便应用在状态栏或日志中精准定位运行环境。

```mermaid
flowchart TD
    Start["创建平台窗口<br/>读取 MacPlatformOptions"] --> Order["生成候选后端顺序<br/>Win32PresenterFactory / X11PresenterFactory"]
    Order --> Loop{"遍历候选 RenderBackendType"}
    Loop -->|"AngleEgl / Wgl / Egl / Glx"| CreateGL["初始化 GPU 上下文与 Skia GRContext"]
    CreateGL --> QueryRenderer["查询 GL_RENDERER 字符串"]
    QueryRenderer --> Blacklist{"EnableDriverBlacklist<br/>且命中 GpuDriverBlacklist?"}
    Blacklist -->|"是（记录拒绝原因）"| Next["释放上下文并尝试下一候选"]
    Blacklist -->|"否（真硬件 GPU）"| Success["返回 GPU ISurfacePresenter<br/>写入 BackendSelectionResult"]
    Loop -->|"Vulkan (EnableVulkan=true)"| ProbeVk["探测原生 Vulkan Loader / 物理设备"]
    ProbeVk -->|"不可用或失败"| Next
    ProbeVk -->|"可用"| Success
    Loop -->|"Software"| CreateCpu["创建 CPU SkSurface 呈现器<br/>(Win32 DIBSection / X11 XPutImage)"]
    CreateCpu --> Success
    Next --> Loop
```

---

## 2. Windows 后端：`MacUI.Sharp.Win32`

### 2.1 原生无边框苹果窗口（Custom Chrome）

为了在 Windows 上完整呈现 macOS 的交通灯标题栏与统一圆角阴影，Win32 宿主直接注册原生窗口类并精细处理桌面窗口管理器（DWM）消息：

- **`WM_NCCALCSIZE`**：当 `MacWindowOptions.BorderlessCustomChrome = true` 且 `wParam != 0` 时，直接移除系统默认非客户区边框并保留最大化状态下的显示器工作区（`MonitorInfo.rcWork`）补偿，防止窗口最大化时边缘溢出屏幕。
- **`WM_NCHITTEST`**：将屏幕坐标转换为客户区 DIP 坐标，回调 `IPlatformWindow.HitTestCallback`：
  - 边缘 6–8 DIP 区域返回 `HTLEFT` / `HTRIGHT` / `HTTOP` / `HTBOTTOM` 及四角缩放码，保留原生 Windows 拖拽缩放与 Aero Snap 贴边分屏能力。
  - 标题栏空白区域返回 `HTCAPTION`，支持原生窗口拖动与双击最大化；交通灯按钮与工具栏交互区域返回 `HTCLIENT`，确保控件事件优先响应。
- **窗口拖动辅助（`BeginWindowDrag`）**：在标题栏控件触发按下拖动时，可通过 `ReleaseCapture()` + `SendMessage(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, 0)` 平滑交接给操作系统原生窗口移动逻辑。
- **系统集成与阴影**：结合 `DwmExtendFrameIntoClientArea` 及 Windows 11 桌面圆角属性（如适用），让无边框窗口依然拥有原生 DWM 阴影和任务栏缩略图动画。

### 2.2 Per-Monitor V2 高 DPI 适配

现代 Windows 多显示器环境常出现 100% 与 150%/200% 混搭场景。`MacUI.Sharp.Win32` 在启用 `MacPlatformOptions.EnablePerMonitorDpi = true` 时：

1. 启动时调用 `SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)`（自动兼容较旧 Windows 10/7 系统回退路径）。
2. 通过 `GetDpiForWindow` 计算逻辑缩放比 `DpiScale = dpi / 96.0f`。
3. 监听 `WM_DPICHANGED`，采用系统建议矩形（`lParam` 指向的 `RECT`）同步调整窗口物理像素尺寸，并触发 `IPlatformWindow.DpiChanged`，使 `SkiaSurfaceHost` 立即以新缩放比重建高清晰度帧缓冲，保证文字与 1px 描边在任何缩放比下均锐利无模糊。

### 2.3 Windows 呈现器优先级与实现细节

`Win32PresenterFactory.GetDefaultOrder(MacPlatformOptions)` 按以下规则生成候选顺序：

| 场景 | 默认尝试顺序 | 说明 |
| :--- | :--- | :--- |
| 默认配置（`EnableVulkan = false`） | `AngleEgl` → `Wgl` → `Software` | 首选 ANGLE（EGL → Direct3D 11），规避 Windows 厂商 OpenGL 驱动碎片化问题 |
| 开启 Vulkan（`EnableVulkan = true`） | `AngleEgl` → `Wgl` → `Vulkan` → `Software` | 在 ANGLE 与 WGL 均失败后探测 `vulkan-1.dll` |
| 自定义 `PreferredBackends` | 按传入列表去重执行，若未包含 `Software` 且全部失败时由兜底策略保障 | 适合需要强制 `Software` 或优先测试特定后端的场景 |

各呈现器实现原理：

- **ANGLE EGL（`RenderBackendType.AngleEgl`）**：通过 `Avalonia.Angle.Windows.Natives` 随包分发的 `av_libGLESv2.dll` / `av_libEGL.dll`，将 OpenGL ES / EGL 调用翻译为原生 **Direct3D 11** 指令，再绑定至 SkiaSharp `GRContext.CreateGl(GRGlInterface.CreateAngle())`。在 Windows 上具备最稳定的驱动兼容性、低功耗与高帧率表现。
- **原生 WGL（`RenderBackendType.Wgl`）**：使用 `opengl32.dll` 与 `gdi32.dll` 创建双缓冲 OpenGL 渲染上下文并校验 `GL_RENDERER`（黑名单过滤 `Microsoft Basic Render Driver`），绑定至 `GRContext.CreateGl()`。
- **Vulkan 探测与桥接（`Win32VulkanProbe` / `Win32VulkanPresenter`）**：动态加载 `vulkan-1.dll` 并校验 `vkCreateInstance`、`vkEnumeratePhysicalDevices`、驱动黑名单与 `vkCreateWin32SurfaceKHR` 导出，将详细诊断信息写入 `BackendSelectionResult`，当宿主运行时或 GPU 不支持 Vulkan Swapchain 时平滑回退至 ANGLE / WGL / 软件渲染。
- **GDI `DIBSection` 软件兜底（`RenderBackendType.Software`）**：使用 `CreateDIBSection` 分配 32 位 BGRA 顶向下位图共享内存，直接包装为 `SKSurface.Create(info, pixelPtr, rowBytes)`，帧末调用 `BitBlt` 提交到窗口 `HDC`。**零 GPU 依赖，100% 可在 RDP、Server Core 和虚拟机中运行。**

### 2.4 Win32 `Imm32` 中文 / CJK 输入法与候选窗跟随

`Win32Window` 深度集成 Windows 原生 `imm32.dll` 输入法管线，实现与系统软件一致的中文拼音 / 五笔 / 日文 / 韩文就地预编辑与候选框精准跟随：

1. **光标矩形同步**：每当焦点控件切换、鼠标点击重定位或文本输入推进光标时，`MacWindowRoot.SyncImeCaretRect()` 读取 `FocusedElement.GetImeCaretRect()`（DIP 坐标），调用 `Win32Window.SetImeCaretRect(MacRect dipRect)`。`Win32ImeHelper.ComputePhysicalCaretRect` 将其乘以当前 `DpiScale` 换算为物理客户区像素坐标。
2. **候选窗与组合窗定位**：`ApplyWin32ImePosition()` 调用 `ImmGetContext(_hwnd)` → `ImmSetCompositionWindow`（`CFS_POINT`）与 `ImmSetCandidateWindow`（`CFS_EXCLUDE` / `CFS_CANDIDATEPOS` 避开当前行高），随后 `ImmReleaseContext` 释放句柄，使微软拼音、搜狗、微信输入法等候选框自动贴合在光标正下方。
3. **实时预编辑与提交事件**：窗口过程拦截 `WM_IME_SETCONTEXT`、`WM_IME_NOTIFY`、`WM_IME_STARTCOMPOSITION`、`WM_IME_COMPOSITION`（通过 `ImmGetCompositionStringW` 读取 `GCS_COMPSTR`、`GCS_CURSORPOS` 与 `GCS_RESULTSTR`）及 `WM_IME_ENDCOMPOSITION`，实时派发 `MacImeCompositionEventArgs`，让输入框在输入拼音过程中即可展示原地下划线预编辑文本；同时结合 `WM_CHAR` 代理对拼装完整支持四字节 Emoji。

### 2.5 原生系统托盘：`Win32TrayIcon`

`Win32PlatformHost` 初始化时自动向 `MacTrayIcon.PlatformBackendFactory` 注册 `Win32TrayIcon`：

- 创建轻量隐藏的 `HWND_MESSAGE` 消息回调窗口处理托盘回调消息（`WM_MACUI_TRAY`），无需侵入主窗体消息循环；
- 调用 `Shell_NotifyIconW`（`NIM_ADD` / `NIM_MODIFY` / `NIM_DELETE`）配合 `NIF_MESSAGE | NIF_ICON | NIF_TIP` 管理系统通知区域图标与悬浮提示；
- 响应左键单击/双击事件，并在右键触发 `WM_RBUTTONUP` / `WM_CONTEXTMENU` 时即时构造原生 Win32 弹出菜单（`CreatePopupMenu` + `AppendMenuW` + `SetForegroundWindow` + `TrackPopupMenuEx`）；
- `ShowNotification(title, message)` 通过 `NIF_INFO` + `NIIF_INFO` 向 Windows 通知中心发送原生气球/Toast 通知。

### 2.6 实验性神奇最小化动画：`Win32GenieAnimator`

当 `IPlatformWindow.MinimizeEffect` 设置为 `MacWindowMinimizeEffect.Genie` 或 `Scale` 时，`Win32Window` 接管最小化、恢复与桌面实时预览（`PlayMinimizeEffectPreview`）：

1. **任务栏与目标槽位探测**：通过 `SHAppBarMessage(ABM_GETTASKBARPOS)` 结合显示器工作区（`Win32GenieMathHelper`）自动识别任务栏方位（Bottom / Top / Left / Right）并计算 56×36 DIP 停靠目标矩形。
2. **禁用系统默认 DWM 动画**：动画启动前调用 `DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, 1)` 临时抑制 Windows 默认生硬收缩动画，结束后在 `finally` 块中恢复，避免双动画叠影。
3. **逐像素透明分层渲染**：`Win32GenieAnimator` 创建 `WS_EX_LAYERED` 顶层透明覆盖窗，复用单块预乘 BGRA32 位图反复调用 `MacGenieEffectRenderer.RenderFrameToBitmap` 并通过 `UpdateLayeredWindow`（`ULW_ALPHA` + `AC_SRC_ALPHA`）以 60–120 FPS 提交屏幕；最小化首帧（`p = 0`）上屏后立即通过 `ShowWindow(hwnd, SW_SHOWMINNOACTIVE)` 隐藏真实窗口，恢复末帧（`p = 0`）上屏后同步执行 `SW_RESTORE` + `SetForegroundWindow` + `RenderNow()`，确保全程零闪烁且零 GDI/HWND 句柄泄漏。

### 2.7 高刷适配、帧率解锁、持久 GPU 保留层与按需休眠

`Win32PlatformHost` 与 `Win32Window`（实现 `IPerformanceWindowCapability`）在消息循环与呈现器中同时兼顾自由帧率与极低待机功耗：

- **持久 GPU 离屏保留层与显存治理**：ANGLE / WGL 呈现器默认通过 `SkiaSurfaceHost` 启用持久 GPU 离屏保留层（`IRetainedSurfaceCapability`），使局部脏矩形重绘跨帧保留像素、避免双/三缓冲闪烁；并按 `MacPerformanceMode` 动态约束 `GRContext` 显存预算（`96 MB` / `48 MB` / `24 MB`），在闲置超时或窗口最小化时自动调用 `PurgeIdleResources()` 释放未锁定资源。
- **高刷探测与自由帧率解锁**：自动探测显示器原生刷新率；通过 `MacFrameRateLimitMode` 支持 `AutoVSync`（跟随显示器 VSync）、`FixedCap`（`15–10000` FPS 任意自定义上限）与 `Unlimited`（动态关闭 `eglSwapInterval(0)` / `wglSwapIntervalEXT(0)` 解锁动画帧率）。
- **事件驱动精准休眠（`RenderOnDemand = true`）**：每轮循环先 `PeekMessageW` 排空原生消息并消费跨线程 `PostToUiThread` 队列，随后查询 `NextWakeDelayProvider`（即 `MacWindowRoot.GetNextAnimationWakeDelaySeconds()`）。当返回正秒数时按精准剩余时间休眠；当无待绘帧且返回 `null` 时调用 **`MsgWaitForMultipleObjects`** 进入内核级零 CPU 占用等待，任一输入事件或 `WM_MACUI_WAKE` 唤醒消息均可立即打断休眠。

### 2.8 V0.2 Windows 原生桌面扩展（对话框、拖放、材质、进度、嵌入与 UIA）

V0.2 在 `MacUI.Sharp.Win32` 中新增了完整的 Windows 桌面集成能力：

- **系统文件对话框（`Win32FileDialogProvider`）**：通过 `comdlg32.dll`（`GetOpenFileNameW` / `GetSaveFileNameW`）与 `shell32.dll`（`SHBrowseForFolderW`）响应 `MacFileDialog`。
- **拖放与关闭拦截**：接入 `WM_DROPFILES` 文件拖放并向上冒泡 `MacFileDropEventArgs`；在 `WM_CLOSE` 前触发可取消的 `Closing` 事件。
- **图标、任务栏进度、系统材质与主题监听**：
  - `SetWindowIcon` 构造 32×32 / 16×16 `HICON` 并通过 `WM_SETICON` 绑定至窗口与任务栏；
  - `SetTaskbarProgress` 通过 `ITaskbarList3` COM vtable 驱动任务栏进度条；
  - `SetBackdrop` 接入 Windows 11 DWM 系统材质（`Mica`、`MicaAlt` / `Tabbed`、`Acrylic`）；
  - `Win32SystemThemeProvider` 读取并监控注册表 `AppsUseLightTheme` 变更。
- **原生子控件嵌入（`Win32NativeChildHost`）**：将 WebView2、VLC 等外部 `HWND` 以 `WS_CHILD | WS_CLIPSIBLINGS` 挂载到 `MacNativeControlHost` 并自动同步物理像素位置。
- **UI Automation 无障碍（`Win32AccessibilityProvider`）**：实现 `IRawElementProviderSimple` / `IRawElementProviderFragment` / `IRawElementProviderFragmentRoot` COM 接口，把 `MacAccessibilityTreeBuilder` 树暴露给 Windows 旁白与辅助工具。

---

## 3. Linux 后端：`MacUI.Sharp.Linux`

### 3.1 X11 无边框窗口与桌面协议

Linux X11 宿主直接通过 P/Invoke 调用 `libX11.so.6`，不依赖 GTK 或 Qt：

- **32 位 ARGB TrueColor 视觉**：优先通过 `XMatchVisualInfo(..., 32, TrueColor)` 查找支持透明通道的 `Visual` 并创建独立 `Colormap`，为圆角窗口外缘的完全透明与合成器（Picom / Mutter / KWin）原生透明叠加奠定基础；若桌面未启用合成器则平滑降级至默认 24 位 Visual。
- **去除系统标题栏（`_MOTIF_WM_HINTS`）**：当 `BorderlessCustomChrome = true` 时，向窗口属性写入 `flags = 2 (MWM_HINTS_DECORATIONS), decorations = 0`，通知主流 X11 窗口管理器（GNOME/Mutter、KDE/KWin、XFCE/Xfwm4、i3/Openbox）隐藏原生边框，由 MacUI.Sharp 完整接管苹果交通灯标题栏。
- **窗口拖动与八向缩放（`_NET_WM_MOVERESIZE`）**：通过向根窗口发送 EWMH `_NET_WM_MOVERESIZE` `ClientMessage` 事件，将拖动标题栏与拖拽窗口边缘交由窗口管理器原生执行，支持平铺与磁吸。
- **窗口状态控制（`_NET_WM_STATE` & `WM_DELETE_WINDOW`）**：通过 `XSetWMProtocols` 拦截关闭按钮事件并触发 `Closed`；通过 `_NET_WM_STATE_MAXIMIZED_HORZ` / `_NET_WM_STATE_MAXIMIZED_VERT` 与 `XIconifyWindow` 实现最大化与最小化。
- **DPI 探测**：按序读取环境变量（`GDK_SCALE` / `QT_SCALE_FACTOR`）与 X11 `Xft.dpi` 资源，自动计算逻辑缩放比 `DpiScale`。

### 3.2 Linux 呈现器优先级与实现细节

`X11PresenterFactory.GetDefaultOrder(MacPlatformOptions)` 的默认策略如下：

| 场景 | 默认尝试顺序 | 说明 |
| :--- | :--- | :--- |
| 默认配置（`EnableVulkan = false`） | `Egl` → `Glx` → `Software` | 优先现代 EGL 渲染路径，兼容新版 Mesa 与 Wayland/XWayland 环境 |
| 开启 Vulkan（`EnableVulkan = true`） | `Egl` → `Glx` → `Vulkan` → `Software` | 在 EGL/GLX 不可用时探测 `libvulkan.so.1` |
| 自定义 `PreferredBackends` | 严格按指定顺序执行 | 便于在无头 Xvfb 或特定显卡下强制指定后端 |

各呈现器实现原理：

- **EGL（`RenderBackendType.Egl`）**：动态绑定 `libEGL.so.1` 与 `libGLESv2.so.2` / `libGL.so.1`，创建绑定到 X11 `Window` 的 `EGLSurface`，读取 `GL_RENDERER` 并执行 `GpuDriverBlacklist` 校验（自动拒绝对 `llvmpipe`、`SVGA3D`、`softpipe` 的低效 GPU 封装，改为更可控的 CPU 软件光栅化）。
- **GLX（`RenderBackendType.Glx`）**：通过 `libGL.so.1` 创建 X11 GLX 上下文并绑定 Skia `GRContext`，同样受黑名单保护。
- **Vulkan 探测（`X11VulkanProbe`）**：动态探测 `libvulkan.so.1` 加载状态与物理设备能力并输出诊断详情。
- **X11 `XPutImage` 软件兜底（`RenderBackendType.Software`）**：分配 CPU 侧 BGRA32 离屏 `SKSurface`，帧末通过 `XCreateImage` / `XPutImage` 一次性刷新到窗口区域，兼容 Xvfb、SSH X11 转发与任何轻量级 Linux 桌面环境。

### 3.3 Linux X11 `XIM` UTF-8 中文输入法支持

`X11Window` 内置轻量级 X Input Method（`XIM`）客户端管线，无缝对接 Linux 桌面主流输入法框架（**fcitx5**、**IBus** 等）：

1. **初始化输入上下文**：窗口创建时调用 `InitializeXim()`，通过 `XOpenIM` 打开显示连接对应的输入法并调用 `XCreateIC` 创建输入上下文（`XIMPreeditNothing | XIMStatusNothing` 风格，关联当前 X11 窗口）；无输入法服务时安全忽略并回退至标准键盘解码。
2. **事件过滤与 UTF-8 提交**：在 `ProcessEvent` 处理 `KeyPress` 前优先调用 `XFilterEvent(ref ev, IntPtr.Zero)`，将正在拼写的按键交给输入法候选框；当输入法确认提交文本时，调用 `Xutf8LookupString`（支持遇到 `XBufferOverflow` 自动扩容缓冲区）完整读取多字节 UTF-8 中文 / 日文 / 韩文 / Emoji 字符串并派发至 `TextInput` 事件。

### 3.4 Linux 系统托盘与桌面通知：`LinuxTrayIcon`

`LinuxPlatformHost` 自动向 `MacTrayIcon.PlatformBackendFactory` 注册 `LinuxTrayIcon`：

- 通过探测 `DISPLAY` / `WAYLAND_DISPLAY` 环境变量识别图形桌面环境，安全维护托盘可见态、提示文本与菜单项快照（在无头容器或 CI 中不抛出异常）；
- 调用 `ShowNotification(title, message)` 时，自动在 `PATH` 中缓存探测桌面通知工具 **`notify-send`** 并异步拉起（`.NET 8+` 使用安全 `ProcessStartInfo.ArgumentList`，`.NET 4.8` 使用防注入转义参数），无缝对接 GNOME / KDE / XFCE 通知守护进程。

### 3.5 Linux X11 神奇最小化动画：`X11GenieAnimator`

`X11GenieAnimator` 为 Linux X11 桌面提供与 Windows 一致的 Genie / Scale 窗口过渡体验：

- 通过 `XMatchVisualInfo(display, screen, 32, TrueColor)` 请求 32 位 ARGB 真彩视觉，并结合独立 `Colormap` 与 `override_redirect = 1` 创建脱离窗口管理器装饰的无边框全透明叠加窗口；
- 复用单块本机像素缓冲与 `SKBitmap`，以 60 FPS 调用 `MacGenieEffectRenderer.RenderFrameToBitmap` 并经由 `XCreateImage` / `XPutImage` 绘制到叠加窗，首帧展示后对主窗口调用 `XIconifyWindow`；
- **安全降级保障**：当运行在无 32 位 ARGB 视觉（例如基础 Xvfb 或未开合成器的极简 WM）时，自动静默退化为标准原生最小化/恢复，绝不崩溃或残留黑块。

### 3.6 Linux 持久 GPU 保留层、帧率解锁与事件驱动休眠

与 Win32 宿主一致，`X11Window` / `WaylandWindow` 实现 `IPerformanceWindowCapability`，EGL / GLX 呈现器启用 `SkiaSurfaceHost` 持久 GPU 离屏保留层与动态 VSync 切换（`eglSwapInterval` / `glXSwapIntervalEXT`），支持 `MacPerformanceMode` 显存治理、`PurgeIdleResources()` 闲置释放以及 `AutoVSync` / `FixedCap` / `Unlimited` 帧率策略；当 `RenderOnDemand = true` 且 `NextWakeDelayProvider` 返回定时延迟或 `null` 时，通过事件描述符阻塞等待进入低占用休眠。

### 3.7 V0.2 Linux 原生桌面扩展（对话框、XDND、AT-SPI2 与可选 Wayland）

V0.2 为 `MacUI.Sharp.Linux` 补齐了与 Windows 对齐的桌面原生集成，并新增了可选的原生 Wayland 宿主：

- **文件对话框与文件拖放**：`LinuxFileDialogProvider` 自动探测调用 `zenity` / `kdialog`；`X11Window` 接入 `XDND` 协议解码 `file://` URI 列表触发 `FilesDropped`。
- **窗口图标、模糊背景与系统主题**：`SetWindowIcon` 写入 EWMH `_NET_WM_ICON`；`SetBackdrop` 支持 KDE/KWin 模糊背景属性；`LinuxSystemThemeProvider` 按序探测 `GTK_THEME`、XDG Desktop Portal 与 `gsettings` 深浅色偏好。
- **原生子窗口与 AT-SPI2 无障碍**：`X11NativeChildHost` 通过 `XReparentWindow` / `XMoveResizeWindow` 嵌入原生 X11 子窗口；`LinuxAccessibilityBridge` 将 `IMacAccessibilityProvider` 语义树映射为 AT-SPI2 角色、状态集与 D-Bus 对象路径。
- **原生 Wayland 可选启用（`WaylandWindow`）**：设置 `MacPlatformOptions.PreferWayland = true`（或调用 `MacApp.Create().PreferWayland()`）时，在可用 Wayland 会话下通过 `libwayland-client` 创建支持每像素透明与 `WaylandEgl` / `WaylandShm` 的原生 Wayland 窗口；无 Wayland 环境时自动无缝回退至 X11 窗口。

---

## 4. 查看运行时后端诊断信息

应用可以在窗口创建后读取 `IPlatformWindow.ActiveBackend`、`RendererDescription` 和 `BackendDiagnostics`，用于状态栏展示或故障排查日志：

```csharp
var diagnostics = window.BackendDiagnostics;
Console.WriteLine($"当前渲染后端: {diagnostics.SelectedBackend} ({diagnostics.RendererDescription})");

foreach (var attempt in diagnostics.Attempts)
{
    string mark = attempt.Succeeded ? "OK" : "SKIP";
    Console.WriteLine($"  [{mark}] {attempt.Backend}: {attempt.Reason}");
}
```

典型输出（例如在 VMware Linux 虚拟机中）：

```text
当前渲染后端: Software (X11 XPutImage Software Surface)
  [SKIP] Egl: Renderer 'SVGA3D; build: RELEASE; LLVM;' is blacklisted.
  [SKIP] Glx: Renderer 'SVGA3D; build: RELEASE; LLVM;' is blacklisted.
  [OK] Software: X11 XPutImage Software Surface
```

---

## 5. 平台能力矩阵与演进路线图

| 目标平台 / 能力 | 当前状态 | 说明 / 规划方向 |
| :--- | :--- | :--- |
| Windows Win32 (`ANGLE` / `WGL` / `DIBSection`) | ✅ 已实现 | 完整支持无边框自绘、Per-Monitor V2 DPI、`Imm32` IME、文件对话框、拖放、Mica/Acrylic 材质、任务栏进度、`Win32NativeChildHost`、`Win32AccessibilityProvider`（UIA）、系统托盘与 Genie 动画 |
| Linux X11 (`EGL` / `GLX` / `XPutImage`) | ✅ 已实现 | 完整支持 32-bit ARGB、Motif/EWMH、`XIM` 中文输入、`zenity`/`kdialog` 对话框、`XDND` 拖放、`_NET_WM_ICON`、`X11NativeChildHost`、`LinuxAccessibilityBridge`（AT-SPI2）、系统托盘与 Genie 动画 |
| Linux 原生 Wayland (`libwayland-client`) | ✅ 可选启用 | 通过 `MacApp.Create().PreferWayland()` 启用 `WaylandWindow`（`WaylandEgl` / `WaylandShm`），支持每像素透明、系统主题监听与 AT-SPI2，不可用时自动回退 X11 |
| 原生 Vulkan Skia 渲染API | 🔬 探测与桥接就绪 | `Win32VulkanPresenter` / `X11VulkanProbe` 已实现硬件、黑名单与表面导出诊断，并在不支持时自动回退 ANGLE / EGL / 软件渲染 |
