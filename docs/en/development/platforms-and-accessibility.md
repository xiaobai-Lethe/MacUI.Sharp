# Platforms & Accessibility

**MacUI.Sharp (`V0.9-RC3` / `0.9.0-rc.3`)** targets **Windows (Win32)** and **Linux (X11 & Native Wayland)** directly through native OS APIs—with zero dependency on WinForms, WPF, GTK, Qt, or SDL. Every platform capability and screen-reader bridge runs consistently across **`.NET Framework 4.8`** and **`.NET 8`–`.NET 11`** (including `PublishAot=true` and `PublishTrimmed=true`) using reflection-free registration (`MacPlatformRegistry` via `[ModuleInitializer]` or `MacDesktopApp.Create()`).

---

## 1. Shared Self-Healing Graphics API Fallback

Both Windows and Linux hosts share the multi-tier presenter selector and runtime recovery engine in `MacUI.Sharp.Abstractions`, ensuring windows start reliably on headless VMs or remote sessions and never black-screen after a GPU driver reset (TDR), sleep/resume cycle, or RDP reconnect:

- **`MacPlatformOptions`**: Configures `PreferredBackends`, `EnableVulkan`, `EnableDriverBlacklist` (default `true`), `AdditionalBlacklistedRenderers`, `PreferWayland`, `EnablePerMonitorDpi`, `PerformanceMode`, `FrameRateMode`, and `RenderOnDemand`.
- **`GpuDriverBlacklist`**: Automatically skips software-emulated OpenGL/EGL renderers that are slower or less stable than direct CPU Skia rasterization (`llvmpipe`, `SVGA3D`, `softpipe`, and `Microsoft Basic Render Driver`).
- **`BackendFallbackSelector.Select<T>`**: Probes candidate backends in priority order and records structured `BackendAttemptRecord` entries exposed via `IPlatformWindow.BackendDiagnostics`.
- **Bounded In-Place Self-Healing & Zero-Copy CPU Recovery**: `Win32AngleEglPresenter`, `Win32WglPresenter`, and `X11GlxEglPresenter` enforce a **sliding 10-second window allowing up to 3 in-place context/surface rebuilds**. If hardware recovery exhausts its budget, `UnrecoverableDeviceLoss` hands control to `Win32PresenterFactory.RecoverPresenter` or `X11PresenterFactory.RecoverPresenter`, which transparently swaps to a zero-copy CPU software presenter (`DIBSection` on Win32, `XPutImage` on X11) and updates `TotalFallbackTransitions` and `LastFallbackReason`.

```mermaid
flowchart TD
    Start["Create Platform Window (MacPlatformOptions)"] --> Route{"Target Desktop Session"}
    Route -->|"Windows (Win32)"| WinOrder["Win32PresenterFactory: AngleEgl -> Wgl -> Vulkan Probe -> Software"]
    Route -->|"Linux X11"| X11Order["X11PresenterFactory: Egl -> Glx -> Vulkan Probe -> Software"]
    Route -->|"Linux Wayland (PreferWayland=true)"| WlOrder["WaylandWindow: WaylandEgl -> WaylandShm (auto-fallback to X11)"]

    WinOrder --> Probe["BackendFallbackSelector + GpuDriverBlacklist Check"]
    X11Order --> Probe
    WlOrder --> WlReady["32 wl_interface Descriptors + wl_surface::frame Pacing"]

    Probe -->|"Hardware GPU Accepted"| GpuActive["GPU ISurfacePresenter + Skia GRContext"]
    Probe -->|"Blacklisted or Unavailable"| Probe
    Probe -->|"No Hardware GPU Available"| CpuFallback["Zero-Copy Software Presenter (Win32 DIBSection / X11 XPutImage)"]

    GpuActive -->|"TDR / EGL_CONTEXT_LOST / glGetGraphicsResetStatusARB"| Heal{"In-Place Rebuilds <= 3 in 10s?"}
    Heal -->|"Rebuild Succeeded"| GpuActive
    Heal -->|"UnrecoverableDeviceLoss"| Recover["Win32 / X11 PresenterFactory.RecoverPresenter"]
    Recover --> CpuFallback
```

You can inspect active graphics API diagnostics at runtime for status bars or support logs:

```csharp
var diagnostics = window.BackendDiagnostics;
Console.WriteLine($"Active backend: {diagnostics.SelectedBackend} ({diagnostics.RendererDescription})");

foreach (var attempt in diagnostics.Attempts)
{
    string status = attempt.Succeeded ? "OK" : "SKIP";
    Console.WriteLine($"  [{status}] {attempt.Backend}: {attempt.Reason}");
}
```

---

## 2. Windows (Win32) Backend (`MacUI.Sharp.Win32`)

`MacUI.Sharp.Win32` registers native Win32 window classes directly and implements the full capability suite (`IAdvancedWindowCapability`, `IWindowSizeConstraintsCapability`, `IWindowAttentionCapability`, `IWindowTitleBarThemeCapability`, `IOsPopupHostCapability`, `IOsDragDropCapability`, `IImeCompositionCapability`, and `IPerformanceWindowCapability`).

### 2.1 Frameless Custom-Chrome Window & Windows 11 Snap Layouts (`HTMAXBUTTON`)

- **Borderless Custom Chrome (`WM_NCCALCSIZE`)**: When `MacWindowOptions.BorderlessCustomChrome` is enabled, `Win32Window` strips the stock non-client border while preserving native DWM shadows, rounded corners, and animations (`DwmExtendFrameIntoClientArea`, dark titlebar hints, and Windows 11 `Mica`, `MicaAlt`, `Acrylic`, and `Tabbed` backdrops). While maximized, bounds are compensated against `MONITORINFO.rcWork` so the window never bleeds under the taskbar or onto an adjacent display.
- **Windows 11 Snap Layouts (`HTMAXBUTTON`)**: `WM_NCHITTEST` translates screen coordinates into client DIPs and delegates to `IPlatformWindow.HitTestCallback` (6–8 DIP resize edges map to `HTLEFT`..`HTBOTTOMRIGHT`, empty titlebar maps to `HTCAPTION`, interactive controls map to `HTCLIENT`). Hitting the green zoom/maximize traffic-light button returns `MacHitTestResult.MaximizeButton`, which `Win32Window` maps directly to **`HTMAXBUTTON`**. Coordinated handling of `WM_NCMOUSEMOVE`, `WM_NCMOUSELEAVE`, `WM_NCLBUTTONDOWN`, and `WM_NCLBUTTONUP` lets Windows 11 show the native **Snap Layouts** flyout on hover while keeping button hover feedback and click-to-maximize intact.
- **Window Constraints & Shell Controls**: `IWindowSizeConstraintsCapability` writes DIP `MaxWidth` / `MaxHeight` (scaled to physical pixels, `0` = unbounded) into `MINMAXINFO.ptMaxTrackSize` during `WM_GETMINMAXINFO`. Native drag handoff uses `ReleaseCapture()` + `WM_NCLBUTTONDOWN (HTCAPTION)`. Full support is included for `OwnerHandle` / `IsModal`, `TopMost`, `ShowInTaskbar`, `WindowOpacity` (`WS_EX_LAYERED`), `ClickThrough` (`WS_EX_TRANSPARENT`), `Win32NativeChildHost` (`WS_CHILD | WS_CLIPSIBLINGS` for WebView2/VLC handles), `Win32GenieAnimator` (`SHAppBarMessage(ABM_GETTASKBARPOS)` + `DWMWA_TRANSITIONS_FORCEDISABLED` + `UpdateLayeredWindow`), and kernel-level 0% CPU idle sleep via `MsgWaitForMultipleObjects`.

### 2.2 ANGLE (D3D11) → WGL → Zero-Copy Software DIB & TDR Recovery

`Win32PresenterFactory.GetDefaultOrder(MacPlatformOptions)` probes **`AngleEgl` → `Wgl` → `[Vulkan probe]` → `Software`**:

| Tier | Implementation | Recovery & Fallback Behavior |
| :--- | :--- | :--- |
| **1. ANGLE EGL (Direct3D 11)** | `Win32AngleEglPresenter` (`av_libGLESv2.dll` translating OpenGL ES 3/2 to **D3D11**, optional `EGL_DIRECT_COMPOSITION_ANGLE`) | Monitors `EGL_CONTEXT_LOST` (`0x300E`), DXGI/D3D11 TDR resets, sleep/resume, and RDP reconnects; performs up to **3 in-place rebuilds per 10 s** before raising `UnrecoverableDeviceLoss`. |
| **2. Native WGL (OpenGL)** | `Win32WglPresenter` (`opengl32.dll`, filtered by `GpuDriverBlacklist` against `Microsoft Basic Render Driver`) | Checks `glGetGraphicsResetStatusARB` / `glGetGraphicsResetStatus` (`GL_GUILTY` / `INNOCENT` / `UNKNOWN_CONTEXT_RESET_ARB`) and `wglMakeCurrent` / `SwapBuffers` failures with the same 10 s / 3-attempt recovery budget. |
| **3. Optional Vulkan Probe** | `Win32VulkanProbe` / `Win32VulkanPresenter` (`EnableVulkan = true`) | Dynamically validates `vulkan-1.dll`, `vkCreateInstance`, physical devices, driver blacklist, and `vkCreateWin32SurfaceKHR` before falling back. |
| **4. Zero-Copy Software DIB** | `Win32SoftwarePresenter` (`CreateDIBSection` 32-bit BGRA shared buffer wrapped as `SKSurface`) | Always available via `Win32PresenterFactory.RecoverPresenter` / `CreateSoftwareFallbackWithDiagnostics`; implements `IDirtyRectPresentCapability` for partial `BitBlt` commits—100% compatible with RDP, Server Core, and GPU-less VMs. |

### 2.3 Per-Monitor V2 DPI & Mixed-DPI Native Popups

- **Per-Monitor V2 Awareness**: Enabling `MacPlatformOptions.EnablePerMonitorDpi` invokes `SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2)` on startup. Per-window DPI detection follows a clean fallback chain: `GetDpiForWindow` → Windows 8.1+ `shcore!GetDpiForMonitor` → `GetDpiForSystem` → GDI `GetDeviceCaps(LOGPIXELSX)`. On `WM_DPICHANGED`, the window applies the system-suggested `RECT` and rebuilds its high-DPI framebuffer synchronously.
- **Multi-Monitor Topology (`Win32ScreenProvider`)**: Implements `IMacScreenProvider` via `EnumDisplayMonitors` (using zero-allocation `[UnmanagedCallersOnly]` callbacks on `.NET 8+`), `GetMonitorInfoW`, `GetDpiForMonitor`, and `EnumDisplaySettingsExW` to report exact physical bounds, work area, DPI scale, and refresh rate per monitor.
- **Mixed-DPI Popups (`Win32OsPopupWindow`)**: Renders context menus, dropdowns, and tooltips in `WS_POPUP | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED` windows via `UpdateLayeredWindow` (`ULW_ALPHA` premultiplied BGRA). When spanning displays with mismatched scales (for example 100%, 150%, and 200%), physical bounds are resolved against `GetDpiForMonitor` without clipping or stealing activation.

### 2.4 Precision Touchpad Smooth Scroll

`Win32Window.ComputeWin32WheelScroll` distinguishes notched mouse wheels from Windows Precision Touchpads and high-resolution wheels:

- Sub-`WHEEL_DELTA` (`< 120`) increments from `WM_MOUSEWHEEL` and `WM_MOUSEHWHEEL` are proportionally scaled to smooth floating-point deltas and flagged with `MacScrollEventArgs.IsPrecisionTouchpad = true`.
- System scroll line and character counts are queried and cached from `SystemParametersInfoW(SPI_GETWHEELSCROLLLINES)` and `SPI_GETWHEELSCROLLCHARS` (including `WHEEL_PAGESCROLL`) so wheel detents respect Windows Settings.

### 2.5 Rich CJK IME Clause Underlines (`Imm32`)

`Win32Window` implements `IImeCompositionCapability` and `IImeCompositionRefreshCapability` for crisp inline Chinese, Japanese, and Korean composition:

1. **Caret & Font Synchronization**: `MacWindowRoot.SyncImeCaretRect()` passes DIP caret coordinates converted to physical pixels for `ImmSetCompositionWindow` (`CFS_POINT`), `ImmSetCandidateWindow` (preferring `CFS_EXCLUDE` to avoid covering the active line, falling back to `CFS_CANDIDATEPOS`), and `ImmSetCompositionFontW` (`LOGFONTW` matching font height and ClearType quality).
2. **Clause Boundaries & Underlines (`GCS_COMPATTR` / `GCS_COMPCLAUSE`)**: During `WM_IME_COMPOSITION`, `Win32Window` reads `GCS_COMPSTR`, `GCS_CURSORPOS`, `GCS_RESULTSTR`, **`GCS_COMPATTR`** attribute bytes, and **`GCS_COMPCLAUSE`** byte-offset boundaries, mapping them into `MacImeCompositionEventArgs.Clauses` (`MacImeClauseSpan` / `MacImeClauseAttribute`: `Input`, `TargetConverted`, `Converted`, `TargetNotConverted`, `InputError`). Text controls render distinct active-clause highlights and unconverted clause underlines natively.
3. **Character Position Queries (`WM_IME_REQUEST` / `IMR_QUERYCHARPOSITION`)**: Handles `IMR_QUERYCHARPOSITION` by populating screen-space `IMECHARPOSITION` (character anchor point, line height, and document bounding rectangle) so Microsoft Pinyin, Sogou, WeChat, Japanese/Korean TSF IMEs, and the Windows emoji panel position accurately, alongside full UTF-16 surrogate-pair assembly in `WM_CHAR`.

### 2.6 NativeAOT COM Vista+ File Dialogs, Clipboard & OLE Drag-and-Drop

- **Vista+ COM File Dialogs (`Win32FileDialogProvider`)**: Activates modern **`IFileOpenDialog`** (single select, `FOS_ALLOWMULTISELECT`, and folder picking via `FOS_PICKFOLDERS`) and **`IFileSaveDialog`** (`COMDLG_FILTERSPEC` filters, `SHCreateItemFromParsingName` initial directories, overwrite confirmation) using **zero-reflection manual COM vtable dispatch** and automatic STA thread marshaling—compiling with zero warnings under `.NET 4.8` and `.NET 8–11` `PublishAot=true`. Silently falls back to `comdlg32.dll` (`GetOpenFileNameW` / `GetSaveFileNameW`) and `SHBrowseForFolderW` only if COM activation fails.
- **Lock-Resilient Rich Clipboard (`Win32Clipboard`)**: Implements `IRichClipboard` across `CF_UNICODETEXT`, `CF_HTML`, RTF, PNG + 32-bit `CF_DIB`/`CF_DIBV5`, `CF_HDROP`, and custom formats with bounded `OpenClipboard` backoff retries (up to 6 attempts: `1 / 2 / 4 / 8 / 12 ms`) to survive clipboard-history or RDP lock contention.
- **Bidirectional OLE Drag-and-Drop (`Win32OleDragDrop`)**: Implements native `IDropTarget` (live `OsDragEntered` / `OsDragOver` / `OsDragLeft` / `OsDropped` feedback) and outbound `DoDragDrop` across files, Unicode text, HTML, RTF, PNG/DIB images, and custom formats (with `WM_DROPFILES` fallback).

### 2.7 Taskbar Attention (`ITaskbarList3` & `FlashWindowEx`), `NOTIFYICON_VERSION_4` Tray & System Theme

- **Taskbar Overlay Badges & Flashing (`IWindowAttentionCapability`)**:
  - `FlashWindow(MacWindowFlashMode, count)` wraps **`FlashWindowEx`** (`Caption`, `Tray`, `All`, `UntilForeground`, `Stop`).
  - `SetTaskbarOverlayIcon` and `SetTaskbarProgress` call **`ITaskbarList3::SetOverlayIcon` (vtable slot 18)** and progress methods through NativeAOT-safe manual COM vtable invocation marshaled to the UI STA thread.
  - Subscribes to `RegisterWindowMessageW("TaskbarButtonCreated")` so restarting `explorer.exe` cleanly releases stale COM pointers, recreates `ITaskbarList3`, and automatically restores taskbar badges and progress state.
- **HiDPI System Tray (`Win32TrayIcon`)**: Uses **`Shell_NotifyIconW`** with **`NOTIFYICON_VERSION_4`** and a hidden top-level `WS_POPUP` callback window receiving `TaskbarCreated` and display/DPI broadcasts. Generates DPI-scaled `HICON` handles on the UI thread, clamps `TrackPopupMenuEx` context menus to the target monitor's work area so menus never clip behind the taskbar, and delivers balloon/toast alerts via `NIF_INFO`.
- **OS Appearance, High Contrast & Accent Color (`Win32SystemThemeProvider`)**: Monitors `AppsUseLightTheme` via `RegNotifyChangeKeyValue`, detects Windows High Contrast (`SystemParametersInfoW(SPI_GETHIGHCONTRAST)` / `HCF_HIGHCONTRASTON`), and reads the DWM accent color (`DwmGetColorizationColor`) mapped perceptually via HSL to `MacAccentColor`.

---

## 3. Linux Backends (`MacUI.Sharp.Linux` — Native Wayland & X11)

`MacUI.Sharp.Linux` ships both a production-grade **Native Wayland** protocol stack and a deep **X11** backend in one package.

### 3.1 Native Wayland Backend

Enable Native Wayland via `MacPlatformOptions.PreferWayland = true`, `MacDesktopApp.Create().PreferWayland(true)`, or `--wayland`. If `WAYLAND_DISPLAY` is unset, `libwayland-client.so.0` is missing, or compositor binding fails, `LinuxPlatformHost` **automatically falls back to X11/XWayland** with zero application changes.

#### 32 Wire Protocol Interfaces (Zero C Wrapper)

`WaylandNative` dynamically binds `libwayland-client.so.0`, `libwayland-egl.so.1`, `libwayland-cursor.so.0`, and `libxkbcommon.so.0`, constructing and self-validating **32 unmanaged C-ABI `wl_interface` descriptors** (`WaylandNative.TryValidateAllProtocolInterfaces(out int interfaceCount)`). Listener callbacks use `[UnmanagedCallersOnly]` on `.NET 8+` and GC-pinned `Cdecl` delegates on `.NET 4.8`:

| Protocol Group | `wl_interface` Descriptors (32 Total) | Responsibility |
| :--- | :--- | :--- |
| **Core Compositor & SHM (10)** | `wl_callback`, `wl_output`, `wl_region`, `wl_touch`, `wl_registry`, `wl_compositor`, `wl_surface`, `wl_shm`, `wl_shm_pool`, `wl_buffer` | Surface commits, frame callbacks, output topology, shared-memory buffers |
| **Input Seat (3)** | `wl_seat`, `wl_pointer`, `wl_keyboard` | Pointer focus, `axis_value120` scroll, XKB keyboard events |
| **Clipboard & DnD (4)** | `wl_data_device_manager`, `wl_data_device`, `wl_data_source`, `wl_data_offer` | Cross-app clipboard transfers and `text/uri-list` drops |
| **XDG Shell (5)** | `xdg_wm_base`, `xdg_surface`, `xdg_toplevel`, `xdg_positioner`, `xdg_popup` | Frameless toplevel windows, maximize/fullscreen/resize, OS popups |
| **Fractional Scale & Viewport (4)** | `wp_fractional_scale_manager_v1`, `wp_fractional_scale_v1`, `wp_viewporter`, `wp_viewport` | Crisp 125% / 150% / 175% fractional HiDPI rendering |
| **Cursor Shape (2)** | `wp_cursor_shape_manager_v1`, `wp_cursor_shape_device_v1` | Compositor-native themed cursor shapes |
| **Native IME (2)** | `zwp_text_input_manager_v3`, `zwp_text_input_v3` | Double-buffered CJK IME pre-edit & caret positioning |
| **Foreign Portal Export (2)** | `zxdg_exporter_v2`, `zxdg_exported_v2` | Export `"wayland:<handle>"` for modal XDG Portal parenting |

#### Key Wayland Subsystems

- **Fractional HiDPI (`wp_fractional_scale_v1` + `wp_viewporter`) & `wl_output` v4**: Consumes `wp_fractional_scale_v1::preferred_scale` (1/120 fixed-point numerator, e.g. `150/120 = 1.25x`, `180/120 = 1.5x`, clamped to `[0.5, 8.0]`), keeps `wl_surface` `buffer_scale = 1`, and maps logical extents with `wp_viewport::set_destination`. Skia rasterizes directly at exact physical pixels—eliminating blurry compositor upscaling. `WaylandOutputManager` (`wl_output` v1–v4) and `WaylandScreenProvider` integrate with `CompositeLinuxScreenProvider` so `MacScreen` APIs stay identical across Wayland and X11.
- **Compositor Frame Pacing (`wl_surface::frame` + `eglSwapInterval(0)`)**: Supports **`WaylandEgl`** (`EGL_PLATFORM_WAYLAND_KHR` + GPU Skia retained surface) and double/triple-buffered **`WaylandShm`** (`WL_SHM_FORMAT_ARGB8888`). `WaylandEgl` enforces `eglSwapInterval(0)` so occluded or minimized windows never stall multi-window dispatch, while asynchronous `wl_surface::frame` (`wl_callback::done`) paces animations tear-free and pairs with `RenderOnDemand` for 0% idle CPU.
- **Protocol-Native Cursors (`wp_cursor_shape_v1`)**: `WaylandCursorManager` binds `wp_cursor_shape_manager_v1` / `wp_cursor_shape_device_v1` to request themed compositor cursors directly, lazily falling back to `libwayland-cursor.so.0` (`wl_cursor_theme` + DPI-scaled cursor surface) on older compositors.
- **Native IME (`zwp_text_input_v3`)**: `WaylandTextInputManager` drives `enable`, `disable`, `set_surrounding_text`, `set_cursor_rectangle`, and `commit`, applying pre-edit, commit text, and surrounding-text deletion atomically on **`zwp_text_input_v3::done`** with accurate UTF-8 byte ↔ C# UTF-16 index conversion for Fcitx5 and IBus.
- **OS Popups (`xdg_popup` + `xdg_positioner`)**: `WaylandOsPopupWindow` configures anchor rectangle, gravity, and full constraint adjustments (`slide_x | slide_y | flip_x | flip_y | resize_x | resize_y`), seat grabs, `repositioned` / `done` light-dismiss, and premultiplied ARGB8888 `wl_shm` frames.
- **XKB Compose, Key Repeat & `axis_value120` Scroll**: Loads compositor keymap fds safely by exact byte length via `xkb_keymap_new_from_buffer` and feeds **`xkb_compose_state`** (`xkb_compose_state_new` / `feed` / `get_status` / `get_utf8` / `get_one_sym`) for dead-key and accented input. `WaylandKeyRepeatController` schedules sub-millisecond repeats from `wl_keyboard::repeat_info` with zero idle wakeups, and `wl_pointer` v8/v9 `axis_value120` powers smooth touchpad scrolling.
- **Portal Parenting (`zxdg_exporter_v2`) & Non-Blocking Clipboard/DnD**: `WaylandForeignExporter` exports `"wayland:<handle>"` via `zxdg_exporter_v2` so XDG Desktop Portal file dialogs attach modally over the Wayland window. `WaylandClipboardAndDnd` (`wl_data_device_manager` v3) short-circuits in-process selection reads and reads external offers over non-blocking POSIX pipes (`O_NONBLOCK` + `poll`, 500 ms timeout, 8 MiB limit) while decoding RFC 2483/8089 `text/uri-list` drops.

### 3.2 Linux X11 Backend

- **Frameless ARGB Chrome, `_NET_WM_PING` & Modal Integrity**: `X11Window` binds `libX11.so.6` directly, preferring 32-bit `TrueColor` ARGB visuals (falling back to 24-bit without a compositor), removing native frames via `_MOTIF_WM_HINTS`, and implementing EWMH `_NET_WM_MOVERESIZE`, `_NET_WM_STATE`, `_NET_WM_ICON`, `_NET_WM_STATE_DEMANDS_ATTENTION`, and `WM_NORMAL_HINTS` (`PMaxSize`). Echoes **`_NET_WM_PING`** replies even during native modal dialogs so Mutter, KWin, and Xfwm4 never flag the app as unresponsive, and enforces in-process modal input blocking (`HasActiveModalChild`).
- **XInput2 2.2+ Smooth Scroll, HiDPI Cursors, Group-0 Shortcuts & Safe XIM**:
  - **`X11SmoothScrollTracker`**: Queries `libXi.so.6` (`XInputExtension` 2.2+) and enumerates `XIScrollClass` / `XITouchClass` valuators, resetting clean baselines on focus, pointer-enter, and device hotplug to eliminate spike jumps, normalizing raw deltas into floating-point scroll ticks, and tagging `IsPrecisionTouchpad`.
  - **`X11CursorThemeHelper`** loads DPI-scaled freedesktop theme cursors (`[16..96]` px) through `libXcursor.so.1` with `XCreateFontCursor` fallback.
  - **`X11KeyboardLayoutHelper`** resolves XKB Group-0 Latin keysyms (`XkbKeycodeToKeysym`, plus evdev hardware keycode fallback) for `Ctrl`/`Meta` shortcuts under non-Latin layouts (Cyrillic, Arabic, Greek, Hebrew, CJK) while preserving QWERTY/AZERTY/QWERTZ/Dvorak/Colemak layouts.
  - **Fixed-Arity XIM**: Calls `setlocale(LC_CTYPE, "")`, invokes top-level `XFilterEvent` before window dispatch, negotiates `XIMPreeditPosition` → `XIMPreeditNothing` with fixed-arity non-variadic P/Invoke wrappers (preventing x86_64/ARM64 C-ABI variadic corruption), and reads UTF-8 text via `Xutf8LookupString`.
- **Modern GLX / EGL with Self-Healing Recovery**: `X11PresenterFactory` probes **`Egl` → `Glx` → `[Vulkan probe]` → `Software`**. `X11GlxEglPresenter` supports reference-counted `EGLDisplay` (`libEGL.so.1`) and modern GLX 1.3+ (`glXChooseFBConfig` + `glXCreateContextAttribsARB` OpenGL 3.3 Robustness with legacy fallback), filtering `llvmpipe`/`SVGA3D`/`softpipe` via `GpuDriverBlacklist`. Context resets (`glGetGraphicsResetStatus`, EGL errors) self-heal in place (up to 3 times per 10 s) or fall back via `X11PresenterFactory.RecoverPresenter` to zero-copy **`X11SoftwarePresenter`** (BGRA32 `XPutImage` + dirty-rect commits).
- **Bidirectional Xdnd v5 + `INCR` (`X11XdndManager`)**: Implements both outbound drag-source loops (`StartOutboundDrag` with pointer/keyboard grab, recursive `XdndAware`/`XdndProxy` discovery, and full `XdndEnter`/`Position`/`Status`/`Drop`/`Finished` negotiation) and rich inbound drops (`text/uri-list`, UTF-8 text, `text/html`, `image/png`, `text/rtf`), including **ICCCM `INCR` chunked transfer** above 256 KiB (128 KiB outbound chunks, up to 16 MiB inbound reassembly).
- **Full ICCCM Clipboard (`X11Clipboard`)**: Supports both **`CLIPBOARD`** and **`PRIMARY`** (middle-click) selections across UTF-8 text, **`text/html`**, **`text/rtf`**, **`image/png`**, `text/uri-list`, and `x-special/gnome-copied-files`. Implements bidirectional ICCCM §2.7.2 **`INCR`** streaming for payloads **> 256 KB** (`IncrThresholdBytes = 262_144`) while preserving unrelated X11 events with `XPutBackEvent`, answers ICCCM `TIMESTAMP`, performs Freedesktop `CLIPBOARD_MANAGER` `SAVE_TARGETS` handoff on window close, and short-circuits in-process transfers without deadlocks.
- **D-Bus StatusNotifierItem (SNI) Tray (`LinuxTrayIcon`)**: Uses dynamic `libdbus-1.so.3` P/Invoke to expose **`org.kde.StatusNotifierItem`** and **`com.canonical.dbusmenu`** (natively supported by KDE Plasma, GNOME AppIndicator, Waybar, XFCE, and LXQt on both X11 and Wayland, with 48 px HiDPI `IconPixmap`, `ToolTip`, and `NameOwnerChanged` watcher recovery), falling back automatically to X11 `_NET_SYSTEM_TRAY_S{n}` XEmbed when no SNI watcher is present.
- **Non-Blocking XDG Portal Dialogs (`LinuxFileDialogProvider`)**: Calls **`org.freedesktop.portal.FileChooser`** asynchronously and pumps `PortalWaitPumpCallback` (`LinuxPlatformHost.PumpEventsDuringModalDialog`) every ~16 ms so `_NET_WM_PING`, repaints, and Wayland events continue seamlessly; falls back safely (zero shell injection) to `zenity` (3.x and 4.0+ compatible) or `kdialog`.
- **XRandR Per-Monitor Refresh Rates & Live Theme Watching**: `X11ScreenProvider` reads XRandR 1.5 monitors, active CRTC clocks (`ComputeModeRefreshRateHz` handling `RR_DoubleScan` / `RR_Interlace`, clamped `[24..1000]` Hz), and `_NET_WORKAREA`, and updates live on `RRScreenChangeNotify` hotplug events. `LinuxSystemThemeProvider` subscribes to live D-Bus `SettingChanged` signals across XDG Desktop Portal `org.freedesktop.appearance`, GNOME `gsettings`, KDE Plasma `kdeglobals`, and `GTK_THEME` with a 2.5 s fallback poll. `X11OsPopupWindow` (32-bit ARGB + pointer grab + `XShape`), `X11NativeChildHost`, and `X11GenieAnimator` complete X11 parity.

---

## 4. Full Cross-Platform Accessibility Architecture

MacUI.Sharp provides end-to-end screen-reader and UI-automation parity on **Windows UI Automation (Narrator, NVDA, Inspect)** and **Linux AT-SPI2 (Orca, Accerciser)** built on one shared, immutable tree model.

### 4.1 100% Semantic Roles (39 Roles) & Accessible Names Across All 125+ Controls

Every concrete public `MacElement` control in `MacUI.Sharp.Controls` implements a dedicated semantic **`MacAccessibilityRole`** (never defaulting to `MacAccessibilityRole.Custom`) and returns a non-empty **`GetAccessibilityName()`**—verified on every build across all 5 TFMs by the automated reflection gate in `V08RC4AccessibilityAndSeries08FreezeTests`.

`MacElement` exposes standard properties (`AccessibilityName`, `AccessibilityHelpText`, `AutomationId`, `AccessibilityLiveRegion` = `"polite"` / `"assertive"`) and virtual overrides (`GetAccessibilityRole()`, `GetAccessibilityName()`, `GetAccessibilityValue()`, `GetAccessibilityCheckedState()`, `GetAccessibilityExpandedState()`, `GetAccessibilitySelectedState()`, `GetAccessibilityReadOnlyState()`).

All **39 `MacAccessibilityRole` values (`0..38`)** map deterministically to both OS accessibility stacks:

| Category | `MacAccessibilityRole` Values (39 Total) | Win32 UIA `ControlTypeId` | Linux AT-SPI2 Role Name |
| :--- | :--- | :--- | :--- |
| **Containers & Chrome (6)** | `Window`, `Pane`, `Dialog`, `Group`, `TitleBar`, `Toolbar` | `Window`, `Pane`, `Window`, `Group`, `TitleBar`, `ToolBar` | `frame`, `panel`, `dialog`, `grouping`, `title bar`, `tool-bar` |
| **Actions & Toggles (5)** | `Button`, `CheckBox`, `RadioButton`, `ToggleSwitch`, `Link` | `Button`, `CheckBox`, `RadioButton`, `CheckBox`, `Hyperlink` | `push-button`, `check-box`, `radio-button`, `toggle-button`, `link` |
| **Text & Documents (3)** | `TextBox`, `Text`, `Document` | `Edit`, `Text`, `Document` | `text`, `label`, `document frame` |
| **Ranges & Pickers (6)** | `Slider`, `ProgressBar`, `ScrollBar`, `Spinner`, `ComboBox`, `Calendar` | `Slider`, `ProgressBar`, `ScrollBar`, `Spinner`, `ComboBox`, `Calendar` | `slider`, `progress-bar`, `scroll-bar`, `spin button`, `combo-box`, `calendar` |
| **Collections & Tables (8)** | `List`, `ListItem`, `Tree`, `TreeItem`, `DataGrid`, `DataItem`, `Header`, `HeaderItem` | `List`, `ListItem`, `Tree`, `TreeItem`, `DataGrid`, `DataItem`, `Header`, `HeaderItem` | `list`, `list-item`, `tree`, `tree-item`, `table`, `table cell`, `header`, `table column header` |
| **Tabs & Menus (5)** | `Tab`, `TabItem`, `MenuBar`, `Menu`, `MenuItem` | `Tab`, `TabItem`, `MenuBar`, `Menu`, `MenuItem` | `page-tab-list`, `page-tab`, `menu bar`, `menu`, `menu-item` |
| **Status, Media & Custom (6)** | `StatusBar`, `Tooltip`, `Separator`, `Image`, `Chart`, `Custom` | `StatusBar`, `ToolTip`, `Separator`, `Image`, `Image`, `Custom` | `status bar`, `tool tip`, `separator`, `image`, `chart`, `unknown` |

### 4.2 Virtual Child Item Nodes for 12 Composite Controls

Canvas-rendered and virtualized controls do not allocate separate `MacElement` objects for every row or cell. Instead, `MacAccessibilityTreeBuilder` synthesizes lightweight virtual `MacAccessibilityNode` children with stable virtual runtime IDs (`>= 0x4000_0000`) bounded to **`MaxVirtualItemsPerControl = 64`** visible items per snapshot so accessibility walks remain `O(visible)` even on 100,000-row datasets:

| Composite Control | Synthesized Virtual Child Nodes | Supported Virtual Actions & Patterns |
| :--- | :--- | :--- |
| **`MacDataGrid`** | `Header` + `HeaderItem` columns, visible `DataItem` rows & cells (`RowIndex` / `ColumnIndex`) | Column sort invoke, row/cell select, checkbox cell toggle, editable cell value update, `Grid` / `GridItem` |
| **`MacTreeView`** | Visible flattened `TreeItem` nodes | Focus, select, `ExpandCollapse` |
| **`MacTreeDataGrid`** | Column `Header` / `HeaderItem` + hierarchical `TreeItem` rows & `DataItem` cells | Sort invoke, select, `ExpandCollapse`, `Grid` / `GridItem` |
| **`MacListView`** | `ListItem` entries | Focus, select, invoke |
| **`MacVirtualListView`** | Visible virtualized `ListItem` window | Focus, select, scroll |
| **`MacCollectionView`** | Visible `ListItem` grid/card items with `RowIndex` / `ColumnIndex` | Focus, select, scroll, `Grid` / `GridItem` |
| **`MacTabView`** | `TabItem` headers | Focus, select, invoke |
| **`MacTabStrip`** | `TabItem` headers | Focus, select, invoke |
| **`MacMenuBar`** | Top-level `MenuItem` entries | Focus, invoke, open/close `ExpandCollapse` |
| **`MacContextMenu`** | Interactive `MenuItem` entries (skipping separators) | Focus, hover/select, invoke |
| **`MacSegmentedControl`** | Standalone segment `Button` nodes (when not hosted inside `MacTabView`) | Focus, select, invoke |
| **`MacSidebar`** | Navigation `ListItem` entries | Focus, select, scroll-into-view |

### 4.3 `IMacAccessibilityPatternProvider` & Live Events

`MacAccessibilityTreeBuilder` implements three layered contracts in `MacUI.Sharp.Abstractions`:

- **`IMacAccessibilityProvider`**: `BuildAccessibilityTree()`, `HitTestAccessibilityNode(MacPoint dipPoint)`, and `GetFocusedAccessibilityNode()`.
- **`IMacAccessibilityActionProvider`**: `FocusAccessibilityNode`, `InvokeAccessibilityNode`, `ToggleAccessibilityNode`, `SetAccessibilityNodeValue`, `TryGetAccessibilityNodeRange`, and `SetAccessibilityNodeRangeValue`.
- **`IMacAccessibilityPatternProvider`**:
  - `TrySelectItem(int runtimeId)`
  - `TryExpandCollapse(int runtimeId, bool expand)`
  - `TryScroll(int runtimeId, double? horizontalPercent, double? verticalPercent)`
  - `TryGetGridCell(int gridRuntimeId, int row, int column)`
  - `TryGetTextRange(int runtimeId, out string text, out int selectionStart, out int selectionLength)`
  - `event Action<MacAccessibilityEventArgs>? AccessibilityEventRaised` covering all 8 `MacAccessibilityEventKind` notifications: `FocusChanged`, `NameChanged`, `ValueChanged`, `SelectionChanged`, `ExpandCollapseChanged`, `ToggleStateChanged`, `StructureChanged`, and `LiveRegionChanged`.

```csharp
var statusBanner = new MacLabel("Ready", MacTypographyRole.Callout)
{
    AutomationId = "workspace.statusBanner",
    AccessibilityName = "Workspace Status",
    AccessibilityLiveRegion = "polite"
};

// Broadcast a live-region announcement through the attached window's MacAccessibilityTreeBuilder
statusBanner.Text = "Saved 12 documents";
if (window.AccessibilityProvider is MacAccessibilityTreeBuilder a11y)
    a11y.NotifyLiveRegionChanged(statusBanner, statusBanner.Text);
```

::: tip Inspect Accessibility Trees Interactively
Press **`F12`** in any app with `.UseDevTools(MacKey.F12)` to open the zero-reflection **Accessibility Tree Preview** tab, or validate roles, names, and virtual child nodes deterministically in CI with `MacUI.Sharp.Headless`. See [Headless Testing & F12 DevTools](/en/usage/headless-and-devtools).
:::

### 4.4 Windows UI Automation (`Win32AccessibilityProvider`)

`Win32AccessibilityProvider` handles `WM_GETOBJECT` (`UiaRootObjectId = -25`) via `uiautomationcore.dll!UiaReturnRawElementProvider`, exposing `IRawElementProviderSimple`, `IRawElementProviderFragment`, and `IRawElementProviderFragmentRoot`. It uses standard COM interop on **`.NET Framework 4.8`** and **NativeAOT-safe `ComWrappers` manual vtables (`Win32UiaComWrappers`)** on **`.NET 8–11`**.

- **11 Supported UIA Control Patterns**:
  - Core action patterns: `Invoke` (`10000`), `Toggle` (`10015`), `Value` (`10002`), and `RangeValue` (`10003`).
  - Deep structural & text patterns: **`Selection`** (`ISelectionProvider`, `10001`), **`SelectionItem`** (`ISelectionItemProvider`, `10010`), **`ExpandCollapse`** (`IExpandCollapseProvider`, `10005`), **`Scroll`** (`IScrollProvider`, `10004`, returning `UiaScrollPatternNoScroll = -1.0` on non-scrollable axes), **`Grid`** (`IGridProvider`, `10006`), **`GridItem`** (`IGridItemProvider`, `10007`), and **`Text`** (`ITextProvider` + `ITextRangeProvider`, `10014`).
- **Live `UiaRaise*` Events with `UiaClientsAreListening()` Fast Guard**: Subscribes automatically to `IMacAccessibilityPatternProvider.AccessibilityEventRaised` and translates notifications into `UiaRaiseAutomationEvent` (`FocusChanged`, `SelectionItem_ElementSelected`, `Selection_Invalidated`, `LiveRegionChanged`), `UiaRaiseAutomationPropertyChangedEvent` (`Name`, `Value`, `ExpandCollapseState`, `ToggleState`), and `UiaRaiseStructureChangedEvent`. Every native call is guarded by **`PlatformInfo.IsWindows && UiaClientsAreListening()`**, guaranteeing zero COM marshaling overhead when no assistive client is active.
- **TTL Snapshot Cache & Safe Threading**: Caches the latest `MacAccessibilityNode` root snapshot for **`SnapshotCacheTtlMs` (default `16 ms`)** so burst UIA tree walks reuse one snapshot without stalling frame pacing; any focus, state, property, or structure event invalidates the cache immediately. Off-thread UIA calls marshal onto `MacDispatcher` with a bounded timeout (`UiThreadMarshalTimeoutMs = 100 ms`) to avoid MTA deadlocks, and `Disconnect()` invokes `UiaDisconnectProvider` cleanly during window teardown.

### 4.5 Linux AT-SPI2 Bridge (`LinuxAccessibilityBridge`)

`LinuxAccessibilityBridge` integrates both X11 and Native Wayland windows with the Linux AT-SPI2 accessibility bus without hard-linking any desktop toolkit:

- **Dynamic `libdbus-1.so.3` Bus Registration**: Loads `libdbus-1.so.3` dynamically at runtime (NativeAOT-safe: `[UnmanagedCallersOnly]` Cdecl object-path message handler on `.NET 8+`, pinned `Cdecl` delegate on `.NET 4.8`). Resolves the accessibility bus address from `AT_SPI_BUS_ADDRESS` or queries `org.a11y.Bus::GetAddress` over the session bus, opens a private connection (`dbus_connection_set_exit_on_disconnect(0)` so daemon restarts never terminate the app), registers `/org/a11y/atspi/accessible/root` (`org.a11y.atspi.Accessible`, `org.a11y.atspi.Application`, `org.freedesktop.DBus.Properties`, `Introspectable`), and embeds into `org.a11y.atspi.Registry` via `org.a11y.atspi.Socket::Embed`.
- **Rich AT-SPI2 Projection & Pattern Delegation**: Projects all 39 roles, computes supported AT-SPI2 D-Bus interfaces (`Accessible`, `Component`, `Action`, `Text`, `EditableText`, `Value`, `Selection`, `Table`, `TableCell`, `Document`, `Image`) and state sets (`visible`, `showing`, `enabled`, `sensitive`, `focusable`, `focused`, `checkable`, `checked`, `selectable`, `selected`, `multi-selectable`, `expandable`, `expanded`/`collapsed`, `editable`/`read-only`, `single-line`/`multi-line`), and delegates actions/patterns (`InvokeAction`, `ToggleAction`, `FocusNode`, `SetValue`, `SelectItem`, `SetExpanded`, `ScrollNode`, `GetTableCell`, `TryGetTextRange`).
- **Live `org.a11y.atspi.Event.Object` Signals & Safe Offline Fallback**: Subscribes to `IMacAccessibilityPatternProvider.AccessibilityEventRaised` and emits live D-Bus signals (`StateChanged` for `focused`/`selected`/`expanded`/`checked`, `PropertyChange` for `accessible-name`/`accessible-value`, `TextChanged` for `insert`/`delete`, `SelectionChanged`, `ChildrenChanged` for `add`/`remove`, and `Announcement` for live regions with `polite`/`assertive` priority). Every emitted signal is also captured in a bounded 64-entry diagnostic ring buffer (`RecentEmittedSignals`), and when `libdbus-1.so.3` or an AT-SPI2 daemon is absent (such as headless CI), the bridge degrades cleanly with zero exceptions.

---

## 5. Cross-Platform Capability Matrix & CI Verification

| Capability | Windows (`MacUI.Sharp.Win32`) | Linux X11 (`MacUI.Sharp.Linux`) | Linux Native Wayland (`MacUI.Sharp.Linux`) |
| :--- | :--- | :--- | :--- |
| **Frameless Chrome & Windowing** | `WM_NCCALCSIZE`, `HTMAXBUTTON` Win11 Snap Layouts, Mica/Acrylic/Tabbed, `WM_GETMINMAXINFO` max size | 32-bit ARGB, `_MOTIF_WM_HINTS`, `_NET_WM_PING`, modal host blocking, `WM_NORMAL_HINTS` `PMaxSize` | `xdg_toplevel` transparent surfaces, compositor resize/move, min/max bounds |
| **Graphics API & Self-Healing** | `ANGLE (D3D11)` → `WGL` → `[Vulkan]` → zero-copy `DIBSection`; 10 s / 3x TDR recovery | `EGL` → modern `GLX 1.3+` → `[Vulkan]` → zero-copy `XPutImage`; 10 s / 3x recovery | `WaylandEgl` (`eglSwapInterval(0)` + `wl_surface::frame`) → `WaylandShm`; auto-fallback to X11 |
| **HiDPI & Multi-Monitor** | Per-Monitor V2 + `GetDpiForMonitor` + `Win32ScreenProvider` refresh rates | `GDK_SCALE` / `Xft.dpi` + XRandR 1.5 per-monitor refresh rates & hotplug | `wp_fractional_scale_v1` + `wp_viewporter` + `wl_output` v4 + `WaylandScreenProvider` |
| **OS Popups** | `Win32OsPopupWindow` (`UpdateLayeredWindow`, mixed-DPI aware) | `X11OsPopupWindow` (32-bit ARGB + pointer grab + `XShape`) | `WaylandOsPopupWindow` (`xdg_popup` + `xdg_positioner` flip/slide/resize) |
| **Scroll, Cursors & Keyboard** | Precision Touchpad sub-120 + `SPI_GETWHEELSCROLLLINES` | XInput2 2.2+ smooth scroll + `libXcursor.so.1` + XKB Group-0 shortcuts | `wl_pointer` `axis_value120` + `wp_cursor_shape_v1` + `xkb_compose_state` + repeat timer |
| **CJK IME** | `Imm32` (`GCS_COMPATTR` / `GCS_COMPCLAUSE` / `IMR_QUERYCHARPOSITION` / `ImmSetCompositionFontW`) | Fixed-arity safe XIM + top-level `XFilterEvent` + `Xutf8LookupString` | `zwp_text_input_v3` double-buffered `done` atomic commit |
| **Clipboard & Drag-and-Drop** | `Win32Clipboard` (retry backoff, HTML/RTF/PNG) + bidirectional OLE DnD | ICCCM `X11Clipboard` (`CLIPBOARD`/`PRIMARY`/`INCR` >256 KB/`SAVE_TARGETS`) + bidirectional Xdnd v5 + `INCR` | `wl_data_device_manager` v3 non-blocking pipe clipboard & `text/uri-list` drops |
| **Native File Dialogs** | NativeAOT COM Vista+ `IFileOpenDialog` / `IFileSaveDialog` (`comdlg32` fallback) | Non-blocking `org.freedesktop.portal.FileChooser` (`PortalWaitPumpCallback`) → `zenity` → `kdialog` | XDG Portal + `zxdg_exporter_v2` `"wayland:<handle>"` modal parent binding |
| **System Tray, Attention & Theme** | `NOTIFYICON_VERSION_4` HiDPI tray + `ITaskbarList3` badges + `FlashWindowEx` + High Contrast / DWM accent | D-Bus SNI (`org.kde.StatusNotifierItem` + `dbusmenu`) + XEmbed fallback + `SettingChanged` / `kdeglobals` | D-Bus SNI + `dbusmenu` + `SettingChanged` / `kdeglobals` |
| **Accessibility** | `Win32AccessibilityProvider`: 39 roles, 11 UIA patterns, `UiaClientsAreListening()` guarded `UiaRaise*`, 16 ms TTL cache, NativeAOT `ComWrappers` | `LinuxAccessibilityBridge`: 39 roles, dynamic `libdbus-1.so.3` AT-SPI2 registration, live `org.a11y.atspi.Event.Object` signals | Shared `LinuxAccessibilityBridge` AT-SPI2 bus registration & live signals |

In addition to 5-TFM zero-warning builds, xUnit v3 tests, `MacUI.Sharp.Headless` UI tests, and `MacUI.Sharp.AotSmoke`, CI runs live Linux compositor window smoke checks (`--live-smoke-ms`) under both **`xvfb-run`** (real `X11Window` + `_NET_WM_PING` + Skia presentation) and headless **`weston`** (`--wayland` verifying all 32 `wl_interface` bindings and `wl_surface::frame` pacing).

---

## Next Steps

- **[Getting Started](/en/usage/getting-started)** — Launch your first cross-platform app with `dotnet new` templates or `MacDesktopApp.Create()`.
- **[125+ Controls Guide](/en/usage/controls-guide)** — Explore every control family, virtualized data grid, and chart type.
- **[Theming & Liquid Glass](/en/usage/theming-and-liquid-glass)** — Configure Classic Sequoia, Liquid Glass refraction, OKLCH themes, and live OS theme tracking.
- **[Headless Testing & F12 DevTools](/en/usage/headless-and-devtools)** — Run display-free CI UI tests and inspect accessibility trees live with `F12` DevTools.
- **[NativeAOT & Packaging](/en/development/nativeaot-and-packaging)** — Publish trimmed and NativeAOT binaries across all 7 official NuGet packages.
- **[FAQ & Troubleshooting](/en/help/faq-and-troubleshooting)** — Troubleshoot Linux libraries, GPU fallback diagnostics, Wayland sessions, and font setup.
