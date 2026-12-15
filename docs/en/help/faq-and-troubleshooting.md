# FAQ & Troubleshooting

This guide covers common runtime, deployment, rendering, input, and CI questions for **MacUI.Sharp (`V0.9-RC3` / `0.9.0-rc.3`)** across **Windows (Win32)** and **Linux (X11 & Native Wayland)** on `.NET Framework 4.8` and `.NET 8`–`.NET 11`.

---

## 1. GPU Rendering API Selection & Self-Healing

MacUI.Sharp probes the most reliable hardware rendering API available on the host machine and falls back cleanly when GPU drivers are missing, virtualized, or reset at runtime.

### Default Backend Priority (ANGLE vs. WGL vs. EGL/GLX vs. Software DIB)

| Platform / Session | Default Probe Order (`RenderBackendType`) | Implementation & Notes |
| :--- | :--- | :--- |
| **Windows (Win32)** | `AngleEgl` → `Wgl` → `[Vulkan]` → `Software` | **`AngleEgl`** (default) translates OpenGL ES / EGL to **Direct3D 11** via the bundled `av_libglesv2.dll`, avoiding fragmented Windows OpenGL drivers. **`Wgl`** uses native `opengl32.dll`. **`Software`** renders directly into a zero-copy Win32 `CreateDIBSection` (32-bit BGRA) and commits only dirty rects with `BitBlt`. |
| **Linux X11** | `Egl` → `Glx` → `[Vulkan]` → `Software` | **`Egl`** binds `libEGL.so.1` + `libGLESv2.so.2`. **`Glx`** negotiates modern GLX 1.3+ contexts via `glXChooseFBConfig` / `glXCreateContextAttribsARB`. **`Software`** presents dirty rects via zero-copy BGRA32 `XCreateImage` / `XPutImage`. |
| **Linux Native Wayland** (`PreferWayland = true`) | `WaylandEgl` → `WaylandShm` | **`WaylandEgl`** binds `libwayland-egl.so.1` with `eglSwapInterval(0)` and `wl_surface::frame` compositor pacing. **`WaylandShm`** uses double/triple-buffered premultiplied ARGB8888 `wl_shm` pools. Falls back to X11/XWayland automatically if Wayland is unavailable. |

> **Optional Vulkan probing**: `RenderBackendType.Vulkan` is only probed (before falling back to `Software`) when `MacPlatformOptions.EnableVulkan = true` or `--vulkan` is passed.

### Inspecting Active Backend & Probe Diagnostics

Read `IPlatformWindow.ActiveBackend` and `IPlatformWindow.BackendDiagnostics` to see which rendering API won and why earlier candidates were skipped:

```csharp
var diag = window.BackendDiagnostics;
Console.WriteLine($"Active Backend: {diag.SelectedBackend} — {diag.RendererDescription}");
foreach (var attempt in diag.Attempts)
{
    Console.WriteLine($"  [{(attempt.Succeeded ? "OK" : "SKIP")}] {attempt.Backend}: {attempt.Reason}");
}
```

### Overriding Backend Order or Forcing Software Mode

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Desktop;

// Quick way: force CPU Software DIB (Win32) / XPutImage (X11)
MacDesktopApp.Create()
    .UseSoftwareRenderer(true)
    .UseContent(root => BuildMainView(root))
    .Run();

// Custom order via MacPlatformOptions (Software fallback is always preserved)
var options = new MacPlatformOptions
{
    EnableVulkan = true,
    PreferredBackends = new[]
    {
        RenderBackendType.Wgl,
        RenderBackendType.AngleEgl,
        RenderBackendType.Vulkan,
        RenderBackendType.Software
    }
};
```

### Driver Blacklist & Runtime GPU Device-Loss Recovery (TDR / RDP)

- **Software/VM GPU Driver Blacklist**: `MacPlatformOptions.EnableDriverBlacklist` defaults to `true`. `GpuDriverBlacklist` automatically skips known problematic virtualized or software GL drivers (`llvmpipe`, `SVGA3D`, `softpipe`, and `Microsoft Basic Render Driver`) and switches straight to stable CPU `Software` rendering. Add extra renderer substrings via `MacPlatformOptions.AdditionalBlacklistedRenderers` when targeting legacy enterprise hardware.
- **Bounded Self-Healing on GPU Reset**: On Windows (ANGLE D3D11 / WGL) and Linux X11 (EGL / GLX), if a GPU TDR reset, driver hot-update, sleep/resume, or Remote Desktop (RDP) reconnect triggers `EGL_CONTEXT_LOST` (`0x300E`), `EGL_BAD_SURFACE`, or `glGetGraphicsResetStatusARB`, the presenter tears down invalid handles and rebuilds the GPU context in place within a bounded budget (**up to 3 rebuilds per 10-second sliding window**).
- **Zero-Crash Software Fallback**: If the hardware driver keeps failing past the retry budget, the window transitions transparently to zero-copy **`Software` DIB / `XPutImage`** (`Win32SoftwarePresenter` / `X11SoftwarePresenter`) without losing UI state or closing the app.

---

## 2. HiDPI Sharp Text & ClearType / `Xft.rgba` Subpixel Geometry

### Windows Per-Monitor V2 DPI Manifest

To keep text and 1px hairline borders razor-sharp on 125%, 150%, 200%, and mixed-DPI multi-monitor setups, declare **Per-Monitor V2 DPI awareness** in `app.manifest` (already included in the official `dotnet new macui-app` / `macui-mvvm` templates):

```xml
<application xmlns="urn:schemas-microsoft-com:asm.v3">
  <windowsSettings>
    <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
    <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2, PerMonitor</dpiAwareness>
  </windowsSettings>
</application>
```

Enable it in your `.csproj`:

```xml
<ApplicationManifest Condition="'$(OS)' == 'Windows_NT'">app.manifest</ApplicationManifest>
```

For **`.NET Framework 4.8`** executables, also keep `DpiAwareness=PerMonitorV2` in `App.config`:

```xml
<configuration>
  <System.Windows.Forms.ApplicationConfigurationSection>
    <add key="DpiAwareness" value="PerMonitorV2" />
    <add key="EnableWindowsFormsHighDpiAutoResizing" value="true" />
  </System.Windows.Forms.ApplicationConfigurationSection>
</configuration>
```

### Text Rendering Modes & Automatic ClearType / `Xft.rgba` Subpixel Detection

MacUI.Sharp combines `MacTextRenderingMode` with automatic OS subpixel panel orientation detection (`MacSubpixelGeometry`, default `Auto`):

- **Windows ClearType detection**: `Win32Window` queries `SystemParametersInfoW` (`SPI_GETFONTSMOOTHING`, `SPI_GETFONTSMOOTHINGTYPE == FE_FONTSMOOTHINGCLEARTYPE`, and `SPI_GETFONTSMOOTHINGORIENTATION`) to detect whether ClearType is enabled and whether the panel is horizontal **RGB** or **BGR** (or disables LCD subpixel AA when ClearType is turned off).
- **Linux X11 `Xft.rgba` detection**: `X11Window.ParseXftRgbaPixelGeometry` reads `Xft.rgba` (or `*Xft.rgba`) from the X11 `RESOURCE_MANAGER` database (`rgb` → `RgbHorizontal`, `bgr` → `BgrHorizontal`, `vrgb` → `RgbVertical`, `vbgr` → `BgrVertical`, `none` → `Unknown`).
- **Zero color fringing on transparent surfaces**: Whenever a surface requires per-pixel alpha (Windows 11 Mica/Acrylic backdrops, Linux 32-bit ARGB windows, translucent `SaveLayer` passes, or OS popups), `SkiaSurfaceHost.ResolveEffectivePixelGeometry(requiresPerPixelAlpha: true)` automatically forces `SKPixelGeometry.Unknown` (grayscale anti-aliasing) to eliminate colored fringes around glyphs while keeping opaque surfaces crisp.

Configure both text rendering and subpixel geometry fluently at startup or at runtime:

```csharp
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

MacDesktopApp.Create()
    .UseHighDpi(true)
    .UseTextRendering(MacTextRenderingMode.Auto) // Auto | ClearTypeGridFit | AntiAliasGridFit | SmoothAntiAlias
    .WithPreferredSubpixelGeometry(MacSubpixelGeometry.Auto) // Auto | RgbHorizontal | BgrHorizontal | RgbVertical | BgrVertical | Unknown
    .UseContent(root => BuildMainView(root))
    .Run();

// Or switch dynamically at runtime (triggers immediate redraw across all windows)
MacConfig.SetTextRenderingMode(MacTextRenderingMode.ClearTypeGridFit);
MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.BgrHorizontal;
```

### Quick HiDPI & Font Troubleshooting Table

| Symptom | Likely Cause | Fix |
| :--- | :--- | :--- |
| Blurry text at 125% / 150% / 200% on Windows | Missing `PerMonitorV2` in `app.manifest`, or Windows Compatibility DPI override enabled on the `.exe` | Add `app.manifest` (plus `App.config` on `net48`), keep `UseHighDpi(true)`, and clear Compatibility high-DPI overrides |
| Red/blue color fringing on BGR monitors or OLED panels | Monitor uses non-standard subpixel layout (e.g., BGR or QD-OLED triangular subpixels) | Run Windows ClearType Tuner, configure `Xft.rgba: bgr` / `Xft.rgba: none` in `~/.Xresources`, or set `.WithPreferredSubpixelGeometry(MacSubpixelGeometry.BgrHorizontal)` / `Unknown` |
| Small UI or missing `Xft.rgba` on Linux X11 | X11 resource database has no DPI or subpixel hint | Add `Xft.dpi: 192` (for 2×) and `Xft.rgba: rgb` to `~/.Xresources` and run `xrdb -merge ~/.Xresources`, or export `GDK_SCALE=2` |
| Blurry text at 125% / 150% / 175% on Linux Wayland | Running under XWayland instead of Native Wayland | Pass `--wayland` or call `.PreferWayland(true)` so `WaylandWindow` binds `wp_fractional_scale_v1` + `wp_viewporter` for native physical-pixel rendering |
| CJK glyphs render as empty boxes ("tofu") on Linux | Minimal container or distro lacks CJK system fonts | Install `fonts-noto-cjk` (Debian/Ubuntu), `google-noto-sans-cjk-fonts` (Fedora), or `noto-fonts-cjk` (Arch), then run `fc-cache -fv` |

---

## 3. Linux X11 / Wayland Session Tips & `xvfb` / `weston` CI Testing

### Distro Runtime Prerequisites

Install standard desktop and font libraries on minimal Linux environments before running interactive windows:

```bash
# Debian / Ubuntu
sudo apt-get update && sudo apt-get install -y \
    libx11-6 libwayland-client0 libwayland-egl1 \
    libfontconfig1 libfreetype6 libegl1 libgl1 libgles2 \
    libdbus-1-3 libglib2.0-bin xdg-desktop-portal zenity \
    fonts-noto-core fonts-noto-cjk

# Fedora / RHEL / Rocky Linux
sudo dnf install -y \
    libX11 wayland-libs-client wayland-libs-egl \
    fontconfig freetype mesa-libEGL mesa-libGL \
    dbus-libs glib2 xdg-desktop-portal zenity \
    google-noto-sans-cjk-fonts

# Arch Linux
sudo pacman -S --needed \
    libx11 wayland fontconfig freetype2 mesa \
    dbus glib2 xdg-desktop-portal zenity \
    noto-fonts noto-fonts-cjk
```

### X11 & Native Wayland Desktop Tips

- **Enabling Native Wayland**: X11 (or XWayland) is the default for maximum compatibility. Opt into Native Wayland with `.PreferWayland(true)` in `MacDesktopApp.Create()` (or `--wayland` in `MacUI.Sharp.Demo`). If `WAYLAND_DISPLAY` is absent or the compositor cannot bind `xdg_wm_base`, MacUI.Sharp automatically falls back to X11 whenever `DISPLAY` is present.
- **Fractional HiDPI on Wayland**: Under Native Wayland, `WaylandWindow` binds `wp_fractional_scale_manager_v1` and `wp_viewporter` to render at exact physical pixels (`buffer_scale = 1` + `wp_viewport::set_destination`). On GNOME, verify `gsettings get org.gnome.mutter experimental-features` includes `'scale-monitor-framebuffer'`; KDE Plasma 6, Sway, and Hyprland enable both protocols by default.
- **Native File Dialogs (XDG Portal & Zenity 4.0+)**: `LinuxFileDialogProvider` prefers `org.freedesktop.portal.FileChooser` via `gdbus` (binding `zxdg_exporter_v2` `"wayland:<handle>"` on Wayland so the modal dialog centers over its parent window) and pumps window events every ~16 ms to prevent "App Not Responding" warnings. When Portal is unavailable, it falls back cleanly to `zenity` (auto-detecting Zenity 3.x vs. Zenity 4.0+ where `--confirm-overwrite` was removed) or `kdialog`.
- **Non-Latin Keyboard Shortcuts on X11**: Switching to Cyrillic, Arabic, Greek, Hebrew, or CJK layouts will **not** break `Ctrl+C` / `Ctrl+V` / `Ctrl+Z` / `Ctrl+A`. `X11KeyboardLayoutHelper` preserves Latin layouts (QWERTY, AZERTY, QWERTZ, Dvorak, Colemak) and falls back to XKB Group 0 and hardware `evdev` keycodes when the active layout emits non-Latin keysyms.
- **System Tray Visibility (`MacTrayIcon.IsNativeSupported`)**: `LinuxTrayIcon` probes D-Bus SNI (`org.kde.StatusNotifierWatcher` + `com.canonical.dbusmenu`, supporting KDE Plasma, Waybar, XFCE, LXQt, and Wayland) first, then falls back to X11 XEmbed. Vanilla GNOME Shell has no built-in tray host unless the **AppIndicator and KStatusNotifierItem Support** extension (`gnome-shell-extension-appindicator`) is enabled; check `trayIcon.IsNativeSupported` before hiding the main window on close.
- **KDE Plasma & GNOME Dark Mode Sync**: `MacConfig.FollowSystemTheme` defaults to `false`. Enable `.FollowSystemTheme(true)` to follow XDG Portal `SettingChanged` via `dbus-monitor` (with `gsettings`, `~/.config/kdeglobals`, and `GTK_THEME` fallbacks).

### Live Compositor Smoke Testing in CI (`xvfb-run` & Headless `weston`)

For unit, component, and snapshot tests, use `MacUI.Sharp.Headless` (zero display server required — see Section 6). When you additionally want to smoke-test **real OS windows** on Linux CI runners (as MacUI.Sharp's own GitHub Actions workflow does), install `xvfb`, `xauth`, and `weston`:

```bash
sudo apt-get update && sudo apt-get install -y --no-install-recommends xvfb xauth weston
```

**Live X11 window smoke test under `xvfb-run`:**

```bash
unset WAYLAND_DISPLAY
timeout 30s xvfb-run -a -s "-screen 0 1280x800x24" \
    dotnet run --project samples/MacUI.Sharp.Demo -c Release -f net10.0 -- --live-smoke-ms 600
```

**Live Native Wayland window smoke test under headless `weston`:**

```bash
runtime_dir="$(mktemp -d)"
chmod 700 "$runtime_dir"
export XDG_RUNTIME_DIR="$runtime_dir"
export WAYLAND_DISPLAY="wayland-ci"
unset DISPLAY

weston --backend=headless-backend.so --socket=wayland-ci --width=1280 --height=800 --idle-time=0 &
WESTON_PID=$!
trap 'kill "$WESTON_PID" 2>/dev/null || true; rm -rf "$runtime_dir"' EXIT

# Wait until the Wayland socket appears, then run with --wayland
for _ in $(seq 1 50); do [ -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ] && break; sleep 0.1; done
timeout 30s dotnet run --project samples/MacUI.Sharp.Demo -c Release -f net10.0 -- --wayland --live-smoke-ms 600
```

> **Tip**: For offline/container Wayland path testing without an interactive session, you can also set `MACUI_ALLOW_HEADLESS_WAYLAND=1` alongside `PreferWayland = true`.

For deeper Win32, X11, Native Wayland, UIA, and AT-SPI2 internals, see [Platforms & Accessibility](/en/development/platforms-and-accessibility).

---

## 4. CJK IME Composition

MacUI.Sharp provides full inline Chinese, Japanese, and Korean IME composition plus 4-byte emoji input across all three desktop backends:

| Backend | Native IME Mechanism | Capabilities |
| :--- | :--- | :--- |
| **Windows (Win32)** | `imm32.dll` (`WM_IME_COMPOSITION`, `WM_IME_REQUEST`) | Caret-anchored candidate window (`ImmSetCompositionWindow`, `ImmSetCandidateWindow` with `CFS_EXCLUDE`, `ImmSetCompositionFontW`), clause underline/selection styling (`GCS_COMPATTR` / `GCS_COMPCLAUSE` → `MacImeClauseSpan`), `IMR_QUERYCHARPOSITION` for modern TSF / Microsoft Pinyin / Sogou / WeChat / Japanese / Korean IMEs, and UTF-16 surrogate pair assembly for emoji |
| **Linux X11** | XIM (`XOpenIM` / `XCreateIC` / `XFilterEvent` / `Xutf8LookupString`) | `setlocale(LC_CTYPE, "")`, top-level `XFilterEvent` dispatch for Fcitx5 / IBus, fixed-arity C-ABI-safe XIM P/Invoke wrappers, `XIMPreeditPosition` (`XNSpotLocation`) caret tracking, and automatic `XBufferOverflow` resizing |
| **Linux Native Wayland** | `zwp_text_input_v3` (`WaylandTextInputManager`) | Double-buffered `enable` / `set_surrounding_text` / `set_cursor_rectangle` / `commit` applied atomically on `zwp_text_input_v3::done` with UTF-8 ↔ UTF-16 offset conversion for Fcitx5 and IBus |

### Common IME Issues & Fixes

1. **Candidate popup appears in the top-left corner of the screen**:
   - Make sure the custom text control has focus (`root.FocusManager.FocusedElement == control`) and overrides `GetImeCaretRect()` to return the active caret rectangle in window DIP coordinates. Built-in editable controls (`MacTextField`, `MacTextArea`, `MacCodeEditor`, `MacCommandPalette`, `MacDataGrid`, `MacAutoCompleteBox`, `MacEditableComboBox`, `MacTagInput`, `MacPropertyGrid`, `MacNumericUpDown`) already implement `IImeCompositionCapability` and update automatically via `MacWindowRoot.SyncImeCaretRect()`.
2. **Cannot activate Chinese/Japanese/Korean input on Linux X11**:
   - Check your session environment variables and active IM daemon:
     ```bash
     export LC_CTYPE=zh_CN.UTF-8   # or ja_JP.UTF-8 / ko_KR.UTF-8
     export XMODIFIERS=@im=fcitx   # or @im=ibus
     ```
   - Ensure the Fcitx5 or IBus daemon is running before launching the app.
3. **Custom Win32 message loop drops composed characters**:
   - If you run a custom Win32 pump instead of `Win32PlatformHost`, **never omit `TranslateMessage(ref msg)`** before `DispatchMessageW` — `imm32.dll` depends on it to generate `WM_IME_COMPOSITION` and `WM_CHAR`.

---

## 5. NativeAOT Trimming, `MacPropertyGrid.BindTarget<T>` & `net48` Deployment

All six runtime library packages (`MacUI.Sharp`, `MacUI.Sharp.Skia`, `MacUI.Sharp.Win32`, `MacUI.Sharp.Linux`, `MacUI.Sharp.Desktop`, and `MacUI.Sharp.Headless`) are annotated with `IsTrimmable=true` and `IsAotCompatible=true` on `.NET 8`–`.NET 11`.

### Why Bare `MacApp.Create().Run()` Fails Under Trimming or NativeAOT

Calling `MacApp.Create().UseContent(...).Run()` without registering a platform host throws at startup under `<PublishAot>true</PublishAot>` or `<PublishTrimmed>true</PublishTrimmed>`:

```text
System.InvalidOperationException: Unable to locate Win32PlatformHost.
Reference MacUI.Sharp.Win32 (and register via UseWin32()/MacPlatformRegistry for NativeAOT)
or supply a host via MacApp.Create().UseHost(...).
```

`MacApp` lives in the platform-agnostic core package `MacUI.Sharp` and only falls back to reflection under JIT. Under NativeAOT (`RuntimeFeature.IsDynamicCodeSupported == false`), reflection fallback is skipped; under ILLink trimming, unreferenced platform assemblies are trimmed away completely.

**Fix — always bootstrap with zero-reflection static registration:**

```csharp
using MacUI.Sharp.Desktop;

// Recommended when referencing MacUI.Sharp.Desktop
MacDesktopApp.Create()
    .UseTitle("NativeAOT App")
    .UseSize(960, 640)
    .UseContent(root => BuildMainView(root))
    .Run();

// Or keep MacApp.Create() and chain .UseDesktopPlatform() (or .UseWin32() / .UseLinux())
```

Because `MacDesktopApp.Create()` dispatches via `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()` on `.NET 8+`, publishing for `win-x64` automatically trims out `MacUI.Sharp.Linux`, and publishing for `linux-x64` trims out `MacUI.Sharp.Win32`.

### NativeAOT-Safe Property Inspection: Use `MacPropertyGrid.BindTarget<T>`

`MacPropertyGrid.BindObject(object?)` inspects properties using runtime reflection (`Type.GetProperties`) and is intentionally marked `[RequiresUnreferencedCode]` on `.NET 8+`. Under `PublishAot=true` or `PublishTrimmed=true`, calling `BindObject` produces `IL2026` trim warnings and may miss trimmed POCO properties at runtime.

Replace `BindObject` with the zero-reflection, strongly-typed **`MacPropertyGrid.BindTarget<T>`** and `MacPropertyDescriptor<T>`:

```csharp
using System;
using System.Globalization;
using MacUI.Sharp.Controls;

public sealed class WorkspaceSettings
{
    public string Name { get; set; } = "MacNotes";
    public bool AutoSave { get; set; } = true;
    public double FontSize { get; set; } = 14.0;
    public string Style { get; set; } = "LiquidGlass";
}

var settings = new WorkspaceSettings();
var propertyGrid = new MacPropertyGrid();

propertyGrid.BindTarget(settings, new[]
{
    new MacPropertyDescriptor<WorkspaceSettings>(
        key: "workspace.name",
        name: "Workspace Name",
        category: "General",
        kind: MacPropertyKind.Text,
        getter: s => s.Name,
        setter: (s, value) => s.Name = value?.ToString() ?? string.Empty,
        description: "Title displayed in the workspace header."),
    new MacPropertyDescriptor<WorkspaceSettings>(
        key: "workspace.autosave",
        name: "Auto-Save",
        category: "General",
        kind: MacPropertyKind.Toggle,
        getter: s => s.AutoSave,
        setter: (s, value) => s.AutoSave = value is bool b && b),
    new MacPropertyDescriptor<WorkspaceSettings>(
        key: "editor.fontSize",
        name: "Font Size",
        category: "Editor",
        kind: MacPropertyKind.Slider,
        getter: s => s.FontSize,
        setter: (s, value) => s.FontSize = Convert.ToDouble(value, CultureInfo.InvariantCulture),
        min: 10,
        max: 28,
        step: 1),
    new MacPropertyDescriptor<WorkspaceSettings>(
        key: "appearance.style",
        name: "Visual Style",
        category: "Appearance",
        kind: MacPropertyKind.Enum,
        getter: s => s.Style,
        setter: (s, value) => s.Style = value?.ToString() ?? "LiquidGlass",
        options: new[] { "Classic", "LiquidGlass" })
});
```

`BindTarget<T>` wires live read/write delegates with zero reflection, zero `IL2026`/`IL3050` warnings, and full support for all `MacPropertyKind` editors (`Text`, `Number`, `Toggle`, `Choice` / `Enum`, `Color`, `Slider`, `ReadOnly`).

### `.NET Framework 4.8` Quick Deployment Checklist

- **Use SDK-style `.csproj` / `<PackageReference>`** (not legacy `packages.config`) so transitive `buildTransitive/net48/*.props` and `*.targets` automatically strip unused Linux `.so` and macOS `.dylib` binaries (~200 MB savings) and stage `av_libglesv2.dll` under `x64/`, `x86/`, and `arm64/`.
- **Set `<Prefer32Bit>false</Prefer32Bit>`** (or explicit `<PlatformTarget>x64</PlatformTarget>`) to prevent `BadImageFormatException` when an AnyCPU `net48` executable launches as 32-bit next to 64-bit native DLLs.
- **Avoid `.NET 5/8+`-only BCL APIs** in shared code targeting `net48` (`MathHelper.Clamp` instead of `Math.Clamp`, `PlatformInfo.IsWindows` instead of `OperatingSystem.IsWindows()`, `IndexOf(..., StringComparison.OrdinalIgnoreCase) >= 0` instead of `Contains(string, StringComparison)`).

For complete packaging, NativeAOT publishing, and 7-package NuGet details, see [NativeAOT & Packaging](/en/development/nativeaot-and-packaging).

---

## 6. Headless UI Testing with `MacUI.Sharp.Headless`

The standalone **`MacUI.Sharp.Headless`** package (`0.9.0-rc.3`) lets you run deterministic UI interaction, layout, IME, clipboard, accessibility, and golden PNG visual regression tests on Windows and Linux CI **without a display server, GPU, Xvfb, or Weston**.

```bash
dotnet add package MacUI.Sharp.Headless --version 0.9.0-rc.3
```

### End-to-End Headless Test Example (`MacTestSession`, `MacVisualTreeQuery` & `MacSnapshotAssert`)

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Theme;
using Xunit;

public sealed class NoteEditorHeadlessTests
{
    [Fact]
    public void EditorHandlesImeCopyPasteAndMatchesSnapshot()
    {
        var input = new MacTextField("Note title") { AutomationId = "note.title" };
        var save = new MacPushButton("Save", MacButtonVariant.Primary) { AutomationId = "note.save" };
        var status = new MacLabel("Ready") { Name = "StatusLabel" };
        save.Clicked += () => status.Text = $"Saved: {input.Text}";

        var rootPanel = new MacStackPanel(MacOrientation.Vertical, 10f)
            .AddRange(input, save, status);

        using var session = MacTestSession.Create(
            content: rootPanel,
            width: 640f,
            height: 400f,
            dpiScale: 2f,
            theme: MacTheme.Light(MacVisualStyle.LiquidGlass));

        // Query controls with zero-reflection DSL
        var titleField = session.FindByAutomationId<MacTextField>("note.title")!;
        var saveButton = session.FindByAutomationId<MacPushButton>("note.save")!;

        // Simulate pointer click, CJK IME composition, isolated clipboard, and deterministic clock
        session
            .Click(titleField)
            .SendImeComposition("biji", cursorIndex: 4, isActive: true, isCommitted: false)
            .SendImeComposition("笔记", cursorIndex: 2, isActive: false, isCommitted: true)
            .PressKey(MacKey.A, MacKeyModifiers.Control)
            .PressKey(MacKey.C, MacKeyModifiers.Control)
            .Click(saveButton);

        session.PumpUntilIdle(maxSeconds: 2.0, stepSeconds: 1.0 / 60.0);

        Assert.Equal("笔记", session.GetClipboardText());
        Assert.Equal("Saved: 笔记", session.FindByName<MacLabel>("StatusLabel")!.Text);

        // Verify balanced Skia canvas Save/Restore stack & offscreen PNG output
        var recorded = session.RenderToRecordingCanvas();
        Assert.True(recorded.HasCommand("DrawText"));

        byte[] png = session.RenderToPngBytes();
        ulong dHash = MacSnapshotAssert.ComputePerceptualHash64(png);
        Assert.NotEqual(0UL, dHash);
    }
}
```

### Common Testing & Runtime Gotchas

- **Cross-OS font hinting drift in golden PNG comparisons**: Windows ClearType and Linux FreeType produce subtle subpixel differences. Use `MacSnapshotAssert.CompareGoldenFile(..., maxDifferentPixelRatio: 0.002, channelTolerance: 2, generateDiffImage: true)` (which outputs a `#FF00FF` magenta diff PNG on mismatch) alongside `ComputePerceptualHash64` / `HammingDistance` for cross-OS resilience.
- **Full app startup testing**: Use `MacApp.Create().UseHeadless(host)` (`MacHeadlessPlatformHost` with `AutoQuitOnRun = true`) to exercise `MacConfig`, `MacDispatcher`, `MacScreen` virtual monitors, and `MacWindowManager` without opening a real OS window.
- **`MacScrollViewer` smooth scroll offset in unit tests**: When `SmoothScrolling = true`, wheel events animate smoothly via `OnAnimationTick`. Call `session.PumpUntilIdle()`, use `scroller.ScrollTo(x, y)`, or set `scroller.SmoothScrolling = false` when asserting exact immediate scroll offsets.
- **Custom animations stopping after one frame under `RenderOnDemand`**: Override `HasActiveAnimation` on your custom `MacElement` so the event loop wakes until your spring or timer settles, then returns to 0 FPS idle sleep.
- **Virtualized controls inside `MacScrollViewer`**: Never wrap `MacDataGrid`, `MacVirtualListView`, `MacTreeView`, `MacCodeEditor`, or `MacColumnView` inside an unbounded `MacScrollViewer` — doing so measures them with `float.PositiveInfinity` height and defeats O(visible) virtualization. Place them in a bounded container (`MacGrid` `Star(1f)` row or `MacDockPanel`).
- **xUnit v3 (`xunit.v3.mtp-v1`) test runner**: Run tests with `dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net10.0`. Do **not** add a manual `Program.cs` to an `xunit.v3.mtp-v1` test project (`<OutputType>Exe</OutputType>` generates the entry point automatically; adding one triggers `CS0017`).

For the full `MacTestSession`, `MacVisualTreeQuery`, `MacSnapshotAssert`, and built-in `F12` DevTools reference, see [Headless Testing & DevTools](/en/usage/headless-and-devtools).

---

## Related Documentation

- [English Home](/en/)
- [Getting Started](/en/usage/getting-started)
- [125 Controls Guide](/en/usage/controls-guide)
- [Theming & Liquid Glass](/en/usage/theming-and-liquid-glass)
- [Headless Testing & DevTools](/en/usage/headless-and-devtools)
- [NativeAOT & Packaging](/en/development/nativeaot-and-packaging)
- [Platforms & Accessibility](/en/development/platforms-and-accessibility)
