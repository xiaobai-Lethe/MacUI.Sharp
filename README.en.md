<div align="center">

<h1>MacUI.Sharp</h1>

<p>
  <strong>A Photorealistic Apple macOS UI Framework in C# / .NET for Windows &amp; Linux Desktop</strong><br/>
  Faithfully recreates both <strong>Classic (macOS Sequoia Frosted)</strong> and <strong>Liquid Glass (macOS 26 Tahoe)</strong> visual generations<br/>
  Ships with <strong>125 Native Controls &amp; Layouts</strong> · <strong>13+ Core Engines</strong> · <strong>Native CJK IME</strong> · <strong>Experimental macOS Genie Effect</strong>
</p>

<p>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml/badge.svg" alt="CI Build" />
  </a>
  <a href="https://xiaobai-Lethe.github.io/MacUI.Sharp/">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/docs.yml/badge.svg" alt="Docs / Wiki" />
  </a>
  <a href="Directory.Build.props">
    <img src="https://img.shields.io/badge/Version-1.0.0--rc.1-007AFF?style=flat-square" alt="Version 1.0.0-rc.1" />
  </a>
  <a href="#support-matrix">
    <img src="https://img.shields.io/badge/TFMs-net48%20%7C%20net8.0%20%7C%20net9.0%20%7C%20net10.0%20%7C%20net11.0-34C759?style=flat-square" alt="TFMs net48 | net8.0 | net9.0 | net10.0 | net11.0" />
  </a>
  <a href="#controls-panorama">
    <img src="https://img.shields.io/badge/Controls-125%20Controls-AF52DE?style=flat-square" alt="125 Controls" />
  </a>
  <a href="#build-and-demo">
    <img src="https://img.shields.io/badge/Tests-2%2C065%20Passed%20(5%20TFMs)-30B0C7?style=flat-square" alt="2,065 Passed (5 TFMs)" />
  </a>
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-MIT-5856D6?style=flat-square" alt="MIT License" />
  </a>
</p>

<p>
  <a href="README.md">简体中文</a> ·
  <strong>English</strong> ·
  <a href="https://xiaobai-Lethe.github.io/MacUI.Sharp/">Online Docs / Wiki</a> ·
  <a href="docs/usage/controls-guide.md">125 Controls Guide</a> ·
  <a href="docs/usage/pro-controls-and-genie.md">Pro Controls &amp; Genie</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="CONTRIBUTING.md">Contributing</a>
</p>

</div>

---

## 2× Retina Visual Showcase Gallery

<p align="center">
  <img src="docs/public/images/studio-overview-light.png" alt="MacUI.Sharp Studio — 14-Page Panoramic Bilingual Showcase (Light Liquid Glass)" width="100%" />
  <br/>
  <sub><strong>MacUI.Sharp Studio 14-Page Panoramic Bilingual Showcase</strong> — 100% coverage of all 125 controls with live Light/Dark mode, Classic/Liquid Glass switching, 8 Apple accents, live <code>zh-CN</code>/<code>en-US</code> switcher, and Experimental Genie Effect</sub>
</p>

<table>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/genie-effect.png" alt="Experimental macOS Genie Effect (32x44 S-Curve Mesh)" width="100%" />
      <br/>
      <strong>Experimental macOS Genie Effect</strong><br/>
      <sub><code>MacGenieEffectRenderer</code> 32×44 raised-cosine S-curve triangle mesh with Win32 <code>WS_EX_LAYERED</code> / Linux X11 32-bit ARGB overlay &amp; automatic taskbar edge detection</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/prostudio-dark.png" alt="Pro Studio Dark Liquid Glass — CodeEditor, PropertyGrid, ColumnView, SvgIcon" width="100%" />
      <br/>
      <strong>Pro Studio Dark Liquid Glass</strong><br/>
      <sub>Showcasing <code>MacCodeEditor</code>, <code>MacPropertyGrid</code>, Finder <code>MacColumnView</code>, <code>MacSplitView</code>, <code>MacKeyRecorder</code>, <code>MacSvgIcon</code>, and <code>MacStatusBar</code></sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/pickers-zh.png" alt="Localized Chinese Calendar & Pickers" width="100%" />
      <br/>
      <strong>Localized Chinese Calendar &amp; Pickers</strong><br/>
      <sub>Powered by <code>MacLocalization.Current</code> for zero-restart <code>zh-CN</code> / <code>en-US</code> switching across <code>MacCalendar</code>, <code>MacDateRangePicker</code>, <code>MacTimePicker</code>, and OKLCH <code>MacColorPicker</code></sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/charts-dark.png" alt="Apple Health Charts & Xcode Workspace (Dark Mode)" width="100%" />
      <br/>
      <strong>Apple Health Charts &amp; Xcode Workspace</strong><br/>
      <sub>6-in-1 vector <code>MacChart</code> (Line / Area / Bar / StackedBar / Pie / Donut), 100K-row virtualized grids, and 4-zone <code>MacDockWorkspace</code></sub>
    </td>
  </tr>
</table>

<details>
<summary>View more 2× Retina screenshots (Pro Studio Light Liquid Glass &amp; Xcode Four-Zone Workspace)</summary>
<br/>
<table>
  <tr>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/prostudio-light.png" alt="Pro Studio Light Liquid Glass" width="100%" />
      <br/>
      <sub><strong>Pro Studio Light Liquid Glass</strong> — Finder Miller columns, syntax-highlighted code editor &amp; property inspector</sub>
    </td>
    <td width="50%" align="center" valign="top">
      <img src="docs/public/images/workspace-dark.png" alt="Xcode Four-Zone Dock Workspace, Finder Dialog & iMessage Chat" width="100%" />
      <br/>
      <sub><strong>Xcode-Style Four-Zone Workspace</strong> — <code>MacDockWorkspace</code>, <code>MacFileDialogView</code> &amp; <code>MacChatView</code></sub>
    </td>
  </tr>
</table>
</details>

---

## Core Engineering Highlights

- 🎨 **Live Dual-Generation Apple Visual Language**: Hot-swap between **Classic (macOS Sequoia frosted vibrancy)** and **Liquid Glass (macOS 26 Tahoe)** as well as Light & Dark modes at runtime, complete with real-time Gaussian `DrawBackdropBlur`, optical `TopSpecularHighlight` rim refraction, and etched micro-grain glass.
- 📐 **True G² Continuous-Curvature Apple Squircles & Bounded LRU Caches**: `SquirclePathBuilder` eliminates corner curvature seams, backed by a thread-safe bounded LRU `SquirclePathCache` and shared `FrostedGrainShaderCache` to eliminate per-frame native allocations.
- 🌈 **OKLCH Perceptual Color Engine & 120Hz RK4 Spring Physics**: Built-in `OklchColorMath` (`sRGB ↔ Linear ↔ LMS ↔ OKLab ↔ OKLCH`) powers all **8 Apple system accents** with automatic ChromaCap contrast balancing; substepped RK4 `SpringAnimation` (`Snappy` / `Smooth` / `Bouncy` / `Gentle`) and invertible `EasingCurves` stay numerically stable across frame drops.
- ⚡ **Retained Incremental Layout & On-Demand Idle Sleep (P0 Engine)**: Per-element dirty flags (`IsMeasureDirty` / `IsArrangeDirty`) bypass unchanged subtrees during layout passes, paired with `RenderOnDemand` idle sleep so static windows consume near-zero CPU/GPU.
- 🈳 **Real SkiaSharp `SKFont` CJK Layout & Native Dual-Platform IME**: `SkiaTextMeasurer` computes glyph-accurate CJK character-by-character wrapping, paired with native Windows **`Imm32`** (Per-Monitor V2 DPI-aware candidate window tracking) and Linux **`XIM`** (`Xutf8LookupString`) plus inline pre-edit underline rendering.
- 🌐 **Built-in Live Localization (`MacLocalization.Current`)**: Instant runtime `zh-CN` / `en-US` switching and custom app dictionaries across built-in controls (`MacCalendar`, `MacDateRangePicker`, `MacFileDialogView`, `MacTourOverlay`, `MacChart`, `MacDataGrid`, and more) with zero hardcoded English-only strings.
- 🧭 **Bidirectional Smooth Scrolling & 100K-Row Virtualization**: Smooth horizontal and vertical `MacScrollViewer` & `MacScrollBar`, alongside O(1) `MacVirtualizingViewport` driving 100,000-row `MacDataGrid`, `MacTreeDataGrid`, and `MacVirtualListView`.
- ✨ **Experimental macOS Genie Effect & Native System Tray**: `MacGenieEffectRenderer` (`MacWindowMinimizeEffect.Genie` / `Scale`) with Win32 `WS_EX_LAYERED` `UpdateLayeredWindow` and Linux X11 32-bit ARGB overlays plus automatic taskbar/dock edge detection, complemented by cross-platform `MacTrayIcon` (`Win32TrayIcon` `Shell_NotifyIconW` / `LinuxTrayIcon`).
- 🛠️ **9 Pro Developer, Finder & System Controls**: `MacCascader`, `MacColumnView` (Finder Miller Columns), `MacSplitView`, `MacKeyRecorder`, `MacStatusBar`, `MacCodeEditor`, `MacPropertyGrid`, `MacSvgIcon` (W3C SVG Path parser + 26 SF-style presets), and `MacTrayIcon`.
- 🛡️ **Zero Third-Party Windowing Dependencies, GPU Blacklist Fallback & 2,065 Headless Tests**: Direct Win32 & X11 integration with `GpuDriverBlacklist` (`llvmpipe`, `SVGA3D`, `softpipe`, `Microsoft Basic Render Driver`) automatically falling back to CPU software rasterization; pure-managed `IMacCanvas` architecture passing **2,065 automated tests (`413 × 5 TFMs`, 0 failures, 0 warnings under `-p:TreatWarningsAsErrors=true`)**.

---

<a id="support-matrix"></a>

## Strict 5-TFM & Dual-Platform Support Matrix

MacUI.Sharp strictly targets **5 modern and enterprise .NET frameworks (`net48;net8.0;net9.0;net10.0;net11.0`, NO `netstandard2.0`)** from a single warning-free codebase verified across every target framework:

| Target Framework (TFM) | Windows (Win32) | Linux (X11) | Test Matrix | Engineering & Deployment Notes |
| :--- | :---: | :---: | :---: | :--- |
| **`net48`** (`.NET Framework 4.8`) | ✅ Native | 🔧 Cross-compile | ✅ 413 Passed | Bundled `ReferenceAssemblies.net48`, `CompilerPolyfills` & `MathHelper` — modernize legacy enterprise WinForms/WPF apps without a runtime migration |
| **`net8.0`** (LTS) | ✅ Native | ✅ Native | ✅ 413 Passed | Recommended LTS runtime with trimming/modern GC friendly design |
| **`net9.0`** | ✅ Native | ✅ Native | ✅ 413 Passed | Full rendering pipeline, IME, Genie mesh & control suite verified |
| **`net10.0`** (LTS) | ✅ Native | ✅ Native | ✅ 413 Passed | Next-generation LTS target verified end-to-end |
| **`net11.0`** | ✅ Native | ✅ Native | ✅ 413 Passed | Cutting-edge .NET runtime validated with zero warnings |

---

## Layered Rendering, IME, Genie & GPU Fallback Architecture

```mermaid
flowchart LR
    Core["MacUI.Sharp Core Element Tree<br/>125 MacElement Controls &amp; Layouts<br/>13+ Core Engines · MacLocalization · MacTrayIcon<br/>Incremental Dirty Layout (IsMeasureDirty / IsArrangeDirty)<br/>MacGenieMeshCalculator · IMacCanvas Decoupled"]

    Skia["MacUI.Sharp.Skia<br/>SkiaMacCanvas · SquirclePathBuilder<br/>SquirclePathCache (LRU) · FrostedGrainShaderCache<br/>SkiaTextMeasurer (SKFont CJK) · BackdropBlur<br/>MacGenieEffectRenderer · SkiaImageCache"]

    subgraph Win["Windows Native Backend (MacUI.Sharp.Win32)"]
        W1["1. ANGLE EGL → D3D11<br/>(av_libGLESv2.dll)"] --> W2["2. Native WGL<br/>(opengl32.dll)"]
        W2 --> W3["3. Vulkan Probe<br/>(Optional EnableVulkan)"]
        W3 --> W4["4. GDI DIBSection<br/>(CPU Software Fallback)"]
        WC["Win32Clipboard · Imm32 CJK IME (DPI-Aware)<br/>Win32GenieAnimator (WS_EX_LAYERED)<br/>Win32TrayIcon (Shell_NotifyIconW) · Per-Monitor V2 DPI"]
    end

    subgraph Lin["Linux Native Backend (MacUI.Sharp.Linux)"]
        L1["1. EGL<br/>(libEGL.so.1)"] --> L2["2. GLX<br/>(libGL.so.1)"]
        L2 --> L3["3. Vulkan Probe<br/>(Optional EnableVulkan)"]
        L3 --> L4["4. X11 XPutImage<br/>(CPU Software Fallback)"]
        LC["X11Clipboard · XIM (Xutf8LookupString)<br/>X11GenieAnimator (32-bit ARGB)<br/>LinuxTrayIcon · X11 CSD &amp; Xft DPI"]
    end

    Guard["GpuDriverBlacklist<br/>Blocks llvmpipe / SVGA3D / softpipe / Basic Render"]

    Core --> Skia
    Skia --> Win
    Skia --> Lin
    Guard -.->|"Safe fallback on hit"| W4
    Guard -.->|"Safe fallback on hit"| L4
```

---

<a id="controls-panorama"></a>

## 125 Controls Panorama Across 13 Categories

MacUI.Sharp delivers **125 concrete `MacElement` controls & layouts**, **`MacTrayIcon`** native system tray support, the **Experimental `MacGenieEffectRenderer`** window transition engine, and **13+ core framework engines**. See the [125 Controls Guide](docs/usage/controls-guide.md) and [Pro Controls & Genie Guide](docs/usage/pro-controls-and-genie.md) for complete APIs and copy-ready C# recipes.

| # | Category | Count | Classic &amp; Liquid Glass | Light &amp; Dark | Representative Controls / Modules | Guide |
| :---: | :--- | :---: | :---: | :---: | :--- | :--- |
| 1 | **Window Chrome &amp; Surfaces** | 14 | ✅ | ✅ | `MacWindowRoot`, `MacTitleBar`, `MacTrafficLights`, `MacToolbar`, `MacSidebar`, `MacCard`, `MacGlassPanel`, `MacBorder`, `MacGroupBox`, `MacDivider`, `MacExpander`, `MacImage`, `MacImagePreview`, `MacWatermark` | [Controls Guide §1](docs/usage/controls-guide.md#1-窗口骨架与展示表面) |
| 2 | **Layout &amp; Scrolling Containers** | 9 | ✅ | ✅ | `MacStackPanel`, `MacGrid`, `MacDockPanel`, `MacWrapPanel`, `MacUniformGrid`, `MacViewbox`, `MacResizablePane`, `MacScrollViewer` (Bidirectional), `MacScrollBar` (H/V) | [Controls Guide §2](docs/usage/controls-guide.md#2-布局与滚动容器) |
| 3 | **Button Family** | 13 | ✅ | ✅ | `MacPushButton`, `MacIconButton`, `MacToggleButton`, `MacToggleButtonGroup`, `MacSplitButton`, `MacDropDownButton`, `MacRepeatButton`, `MacHyperlinkButton`, `MacFloatButton`, `MacBackButton`, `MacHelpButton`, `MacDisclosureButton`, `MacStepper` | [Controls Guide §4](docs/usage/controls-guide.md#4-按钮家族) |
| 4 | **Menus, Spotlight &amp; Overlays** | 13 | ✅ | ✅ | `MacMenuBar`, `MacContextMenu`, `MacCommandPalette` (`⌘K`), `MacPopover`, `MacPopup`, `MacPopupLayer`, `MacTooltip`, `MacAlertDialog`, `MacSheet`, `MacDrawer`, `MacToastManager`, `MacNotificationCenter`, `MacTourOverlay` | [Menus &amp; Overlays](docs/usage/menus-and-overlays.md) |
| 5 | **Selectors, Toggles &amp; Transfer** | 12 | ✅ | ✅ | `MacSwitch`, `MacCheckBox`, `MacRadioButton`, `MacSegmentedControl`, `MacPopUpButton`, `MacComboBox`, `MacEditableComboBox`, `MacAutoCompleteBox`, `MacMultiSelect`, `MacTagInput`, `MacCheckBoxList`, `MacTransfer` | [Menus &amp; Overlays §5](docs/usage/menus-and-overlays.md#5-选择器家族macpopupbuttonmacmultiselectmactransfer-等) |
| 6 | **Text &amp; Rich Form Inputs** | 9 | ✅ | ✅ | `MacLabel`, `MacTextField`, `MacSearchField`, `MacTextArea`, `MacNumericUpDown`, `MacOtpInput`, `MacFileUploadDragger`, `MacSearchHighlightText`, `MacSelectableText` | [Menus &amp; Overlays §6](docs/usage/menus-and-overlays.md#6-高级文本与表单输入mactextareamactextfield-剪贴板与撤销重做) |
| 7 | **Date, Time &amp; Color Pickers** | 7 | ✅ | ✅ | `MacCalendar`, `MacDatePicker`, `MacDateRangePicker`, `MacTimePicker`, `MacColorWell`, `MacColorPicker`, `MacColorView` | [Pickers &amp; Display](docs/usage/pickers-and-display.md) |
| 8 | **Feedback, Badges &amp; Indicators** | 17 | ✅ | ✅ | `MacAlertBanner`, `MacBadge`, `MacTag`, `MacAvatar`, `MacAvatarGroup`, `MacSkeleton`, `MacEmptyState`, `MacResultView`, `MacProgressBar`, `MacProgressRing`, `MacCapacityIndicator`, `MacSlider`, `MacRangeSlider`, `MacRatingIndicator`, `MacRelevanceIndicator`, `MacBatteryIndicator`, `MacSignalIndicator` | [Controls Guide §9](docs/usage/controls-guide.md#9-反馈徽章进度与指示器) |
| 9 | **Navigation, Collapse &amp; Markdown** | 13 | ✅ | ✅ | `MacTabView`, `MacListView`, `MacBreadcrumb`, `MacPagination`, `MacSteps`, `MacPageHeader`, `MacCollapse`, `MacDescriptions`, `MacStatistic`, `MacTimeline`, `MacCarousel`, `MacPipsPager`, `MacMarkdownView` | [Pickers &amp; Display §6–15](docs/usage/pickers-and-display.md#6-路径面包屑macbreadcrumb) |
| 10 | **Enterprise Grids, Trees &amp; Charts** | 7 | ✅ | ✅ | `MacDataGrid` (100K-row virtualized), `MacTableView`, `MacTreeView`, `MacTreeDataGrid`, `MacTreeSelect`, `MacVirtualListView`, `MacChart` (Line / Area / Bar / StackedBar / Pie / Donut) | [Enterprise Data &amp; Charts](docs/usage/enterprise-data-and-charts.md) |
| 11 | **Workspaces, Finder &amp; Messaging** | 3 | ✅ | ✅ | `MacDockWorkspace` (Xcode 4-zone docking), `MacFileDialogView` (Finder dialog), `MacChatView` (iMessage view) | [Enterprise Data §8–10](docs/usage/enterprise-data-and-charts.md#8-xcode-风格四区可停靠工作区macdockworkspace) |
| 12 | **Pro Developer, Finder &amp; Experimental Suite** | **8 Controls** + Tray + Genie | ✅ | ✅ | `MacCascader`, `MacColumnView` (Finder Miller Columns), `MacSplitView`, `MacKeyRecorder`, `MacStatusBar`, `MacCodeEditor`, `MacPropertyGrid`, `MacSvgIcon` (W3C SVG Path parser + 26 SF presets), **`MacTrayIcon`** (Native Tray), **`MacGenieEffectRenderer`** (Experimental Genie/Scale) | [Pro Controls &amp; Genie](docs/usage/pro-controls-and-genie.md) |
| 13 | **Core Engines, i18n &amp; Infrastructure** | **13+ Modules** | ✅ | ✅ | `MacObservableProperty<T>`, `MacObservableList<T>`, `MacRelayCommand`, `MacValidator<T>`, `PopupPositioner`, `MacVirtualizingViewport`, `MacSelectionModel`, `IMacClipboard`, `MacTextSelection`, `MacUndoRedoStack<T>`, `MacImageSource`, `SpringAnimation`, `OklchColorMath`, `MacLocalization`, `SkiaTextMeasurer`, `SquirclePathCache` | [Binding &amp; Popups](docs/usage/data-binding-and-popups.md) |

> **Inventory Check**: Categories 1–12 encompass exactly **125 concrete `MacElement` controls & layout containers** (`14 + 9 + 13 + 13 + 12 + 9 + 7 + 17 + 13 + 7 + 3 + 8 = 125`), plus native `MacTrayIcon`, Experimental `MacGenieEffectRenderer`, and 13+ core infrastructure engines.

---

## Modular NuGet Packages

Every NuGet package ships multi-targeted assemblies for all 5 TFMs (`net48;net8.0;net9.0;net10.0;net11.0`), XML documentation, and portable `.snupkg` symbols:

| NuGet Package | Responsibility &amp; Included Modules | Ideal For |
| :--- | :--- | :--- |
| **`MacUI.Sharp`** | Pure-managed core: all 125 controls &amp; layouts, OKLCH themes, RK4 spring physics, incremental dirty layout, `MacLocalization`, MVVM binding &amp; validation, virtualization engine, `MacGenieMeshCalculator`, `MacTrayIcon`, `IMacCanvas` / `RecordingCanvas` | Shared UI libraries, custom controls, headless CI unit testing |
| **`MacUI.Sharp.Skia`** | SkiaSharp 2D/GPU engine: `SkiaMacCanvas`, `SquirclePathBuilder`, `SquirclePathCache` (LRU), `FrostedGrainShaderCache`, `SkiaTextMeasurer` (`SKFont` CJK), Liquid Glass backdrop blur, `MacGenieEffectRenderer`, `SkiaImageCache`, `SkiaSnapshotExporter` | Cross-platform rendering &amp; 2× Retina offscreen PNG export |
| **`MacUI.Sharp.Win32`** | Windows native host: `Win32PlatformHost`, `Win32Window`, borderless traffic lights / DWM, Per-Monitor V2 DPI, ANGLE/WGL/Vulkan/GDI presenters, `Win32Clipboard`, native `Imm32` IME, `Win32GenieAnimator` (`WS_EX_LAYERED`) &amp; `Win32TrayIcon` (`Shell_NotifyIconW`) | Windows desktop apps (`net48` &amp; `net8.0–11.0`) |
| **`MacUI.Sharp.Linux`** | Linux X11 native host: `LinuxPlatformHost`, `X11Window`, 32-bit ARGB CSD, `_NET_WM_MOVERESIZE`, EGL/GLX/Vulkan/XPutImage presenters, `X11Clipboard`, native `XIM` (`Xutf8LookupString`), `X11GenieAnimator` (32-bit ARGB) &amp; `LinuxTrayIcon` | Linux desktop apps (`net8.0–11.0`) |

```bash
# Install the full cross-platform desktop suite (Windows & Linux)
dotnet add package MacUI.Sharp --prerelease
dotnet add package MacUI.Sharp.Skia --prerelease
dotnet add package MacUI.Sharp.Win32 --prerelease
dotnet add package MacUI.Sharp.Linux --prerelease
```

---

## Quick Start (C#)

This minimal, complete application compiles cleanly across **`.NET Framework 4.8` and `.NET 8–11`**, featuring borderless traffic-light chrome, live Classic / Liquid Glass switching, `RenderOnDemand` idle sleep, `⌘K` Spotlight command palette, and **Experimental macOS Genie Effect enabled in just 2 lines**:

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;

// 1. Choose active runtime language (switch to MacLocalization.ChineseSimplified anytime)
MacLocalization.Current.CurrentLanguage = MacLocalization.English;

// 2. Select zero-dependency native platform host (Win32 or Linux X11)
using IPlatformHost host = PlatformInfo.IsWindows
    ? new Win32PlatformHost()
    : new LinuxPlatformHost();

// 3. Create borderless macOS window — enable Experimental Genie Effect in 2 lines
var windowOptions = new MacWindowOptions
{
    Title = "Hello MacUI.Sharp",
    Width = 1080,
    Height = 700,
    BorderlessCustomChrome = true,
    StartCentered = true,
    TransitionOptions = new MacWindowTransitionOptions
    {
        MinimizeEffect = MacWindowMinimizeEffect.Genie // Options: None / Genie / Scale
    }
};

var platformOptions = new MacPlatformOptions
{
    EnableDriverBlacklist = true,
    EnablePerMonitorDpi = true,
    RenderOnDemand = true, // Retained idle sleep when no layout/animation is active
    TargetFps = 60
};

using IPlatformWindow window = host.CreateWindow(windowOptions, platformOptions);

// 4. Build MacWindowRoot with live Classic Sequoia & macOS 26 Liquid Glass toggling
var root = new MacWindowRoot(
    MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue));

root.TitleBar.Title = "Hello MacUI.Sharp";
root.TitleBar.Subtitle = $"{host.PlatformName} · {window.ActiveBackend}";

var statusLabel = new MacLabel("Active Appearance: Light Liquid Glass · Experimental Genie Effect Enabled (minimize to preview)", MacTypographyRole.Body)
{
    IsSecondary = true
};

var darkToggle = new MacSwitch(isOn: false);
darkToggle.Toggled += isDark =>
{
    root.Theme = root.Theme.WithMode(isDark ? MacThemeMode.Dark : MacThemeMode.Light);
    statusLabel.Text = isDark
        ? "Active Appearance: Dark Liquid Glass"
        : "Active Appearance: Light Liquid Glass";
};

var styleSegments = new MacSegmentedControl("Classic", "Liquid Glass") { SelectedIndex = 1 };
styleSegments.SelectedIndexChanged += idx =>
{
    root.Theme = root.Theme.WithStyle(idx == 1 ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
};

var palette = new MacCommandPalette(new[]
{
    new MacCommandPaletteItem("toggle-dark", "Toggle Dark / Light Mode", "Appearance", "⇧⌘D", MacIconGlyph.Moon,
        () => darkToggle.IsOn = !darkToggle.IsOn),
    new MacCommandPaletteItem("toggle-glass", "Toggle Classic / Liquid Glass", "Appearance", "⇧⌘G", MacIconGlyph.Sparkles,
        () => styleSegments.SelectedIndex = styleSegments.SelectedIndex == 1 ? 0 : 1)
});

var spotlightBtn = new MacPushButton("Open Command Palette (⌘K)", MacButtonVariant.Primary)
{
    Icon = MacIconGlyph.Sparkles
};
spotlightBtn.Clicked += () => palette.Open(root.PopupLayer);

var kpiRow = new MacStackPanel(MacOrientation.Horizontal, spacing: 14f)
    .AddRange(
        new MacStatistic("Controls", 125) { TrendText = "13 Categories", TrendDirection = MacTrendDirection.Up },
        new MacStatistic("Target Frameworks", 5, suffix: " TFMs") { TrendText = "net48–11", TrendDirection = MacTrendDirection.Up },
        new MacStatistic("Unit Tests", 2065) { TrendText = "0 Warnings", TrendDirection = MacTrendDirection.Up });

var heroCard = new MacCard("Welcome to MacUI.Sharp 1.0", "Photorealistic Apple macOS UI for Windows & Linux")
{
    Content = new MacStackPanel(MacOrientation.Vertical, spacing: 14f)
        .AddRange(
            statusLabel,
            kpiRow,
            new MacStackPanel(MacOrientation.Horizontal, spacing: 12f)
                .AddRange(styleSegments, new MacLabel("Dark Mode"), darkToggle, spotlightBtn))
};

root.Sidebar = new MacSidebar { Width = 228f }
    .AddItem(new MacSidebarItem("overview", "Overview", MacIconGlyph.Overview, Badge: "14", Section: "Workspace"))
    .AddItem(new MacSidebarItem("prostudio", "Pro Studio", MacIconGlyph.Sparkles, Badge: "9 Pro", Section: "Workspace"))
    .AddItem(new MacSidebarItem("controls", "125 Controls", MacIconGlyph.Sliders, Badge: "125", Section: "Workspace"))
    .AddItem(new MacSidebarItem("settings", "Preferences", MacIconGlyph.Settings, Section: "System"));

root.Content = new MacScrollViewer
{
    Content = new MacStackPanel(MacOrientation.Vertical, spacing: 16f)
        .WithPadding(24f)
        .Add(heroCard)
};

// 5. Attach native window (wires traffic lights, clipboard, Imm32/XIM IME, Genie & on-demand rendering)
root.AttachPlatformWindow(window);
host.Run(window);
```

---

<a id="build-and-demo"></a>

## Build, Verification & 14-Page Studio Demo CLI

### Build, 2,065 Unit Tests & NuGet Packaging

```bash
# Zero-warning strict build across all 5 TFMs (net48;net8.0;net9.0;net10.0;net11.0)
dotnet build MacUI.Sharp.sln -p:TreatWarningsAsErrors=true

# Run all 2,065 headless xUnit v3 tests (413 × 5 TFMs, runs in headless CI containers)
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj

# Run tests for a single target framework (e.g., net48 or net11.0)
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net48
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net11.0

# Pack all 4 NuGet packages and .snupkg symbol packages
dotnet pack MacUI.Sharp.sln -c Release -o ./artifacts/nupkg
```

### Interactive 14-Page Bilingual MacUI.Sharp Studio Demo

`samples/MacUI.Sharp.Demo` ships an interactive **14-page bilingual MacUI.Sharp Studio** (`overview`, `prostudio`, `buttons`, `inputs`, `menus`, `selectors`, `pickers`, `feedback`, `navigation`, `datagrid`, `charts`, `workspace`, `layouts`, `glass`) with 100% control coverage, live language switcher, Settings drawer, and Experimental Genie Effect controls:

```bash
# Launch MacUI.Sharp Studio in English with Experimental Genie Effect pre-enabled
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --genie

# Launch in Simplified Chinese (default) with automatic best GPU backend
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang zh

# Open directly to Pro Studio in Dark Liquid Glass with Purple accent
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --page prostudio --theme dark --style glass --accent purple

# Enable Scale Effect, force CPU software rasterization, or enable Vulkan probe
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --scale-effect
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --software
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --vulkan

# Headlessly export a 2× Retina Genie Effect demonstration PNG (p = 0.45)
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --screenshot-genie out/genie-effect.png

# Headlessly export all 14 Studio pages at 2× Retina DPI (no GPU or display required)
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --screenshot-all out/gallery

# Display full CLI options reference
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --help
```

---

## Online Wiki & Complete Documentation Map

> 📖 **Online Documentation Website (VitePress · GitHub Pages)**: **[https://xiaobai-Lethe.github.io/MacUI.Sharp/](https://xiaobai-Lethe.github.io/MacUI.Sharp/)** — full-text search, dark/light mode, and complete guides.

| Section | Repository Guide | Summary |
| :--- | :--- | :--- |
| **Usage** | [Getting Started](docs/usage/getting-started.md) | Environment setup, `.NET 4.8` &amp; `.NET 8–11` configuration, `MacWindowOptions` / `MacPlatformOptions`, and Studio Demo |
| **Usage** | [125 Controls Guide](docs/usage/controls-guide.md) | Complete index across 13 categories (125 UI controls &amp; 13+ core engines), property/event tables, and copy-ready C# recipes |
| **Usage** | [Pro Controls, System Tray &amp; Genie Effect](docs/usage/pro-controls-and-genie.md) | Deep dive into `MacCascader`, `MacColumnView`, `MacSplitView`, `MacKeyRecorder`, `MacStatusBar`, `MacCodeEditor`, `MacPropertyGrid`, `MacSvgIcon`, `MacTrayIcon` &amp; Experimental `MacGenieEffectRenderer` |
| **Usage** | [Theming &amp; Liquid Glass](docs/usage/theming-and-liquid-glass.md) | Light/Dark modes, Classic Sequoia vs. macOS 26 Liquid Glass, 8 Apple accents, OKLCH math, and 11-tier Apple typography |
| **Usage** | [Data Binding, Validation, Popups &amp; Virtualization](docs/usage/data-binding-and-popups.md) | `MacObservableProperty<T>`, `MacObservableList<T>`, `MacRelayCommand`, `MacValidator<T>`, `MacPopupLayer`, `MacVirtualizingViewport`, `IMacClipboard` &amp; `MacImageSource` |
| **Usage** | [Menus, Selectors, Inputs &amp; Overlays](docs/usage/menus-and-overlays.md) | `MacMenuBar`, `MacContextMenu`, `MacCommandPalette` (`⌘K`), selectors/transfer, `MacTextArea` clipboard/undo-redo, `MacToastManager`, `MacNotificationCenter`, `MacDrawer` &amp; `MacTourOverlay` |
| **Usage** | [Pickers, Navigation &amp; Data Display](docs/usage/pickers-and-display.md) | `MacCalendar`, `MacDatePicker`, `MacDateRangePicker`, `MacTimePicker`, `MacColorWell`/`MacColorPicker`, `MacBreadcrumb`, `MacPagination`, `MacSteps`, `MacCollapse`, `MacDescriptions`, `MacStatistic`, `MacTimeline`, `MacCarousel` &amp; `MacMarkdownView` |
| **Usage** | [Enterprise Data Grids, Trees, Charts &amp; Workspaces](docs/usage/enterprise-data-and-charts.md) | 100K-row virtualized `MacDataGrid` / `MacTableView`, `MacTreeView` / `MacTreeDataGrid` / `MacTreeSelect` / `MacVirtualListView`, 6-in-1 `MacChart`, `MacDockWorkspace`, `MacFileDialogView` &amp; `MacChatView` |
| **Usage** | [Migration Guide (AntdUI / Avalonia / macos_ui / WinForms)](docs/usage/migration-guide.md) | Side-by-side control mappings and practical before/after examples from AntdUI, Avalonia, Flutter `macos_ui`, and `.NET 4.8` WinForms |
| **Development** | [Architecture Guide](docs/development/architecture.md) | Layered architecture, incremental dirty-flag two-pass layout, `IMacCanvas` decoupling, `SquirclePathCache`, and 5-TFM / `net48` polyfills |
| **Development** | [Platform Backends &amp; GPU Fallback](docs/development/platform-backends.md) | Win32 borderless chrome / Per-Monitor V2 DPI / `Imm32` IME / `WS_EX_LAYERED` Genie / ANGLE→WGL→DIBSection &amp; Linux X11 / `XIM` / ARGB Genie / EGL→GLX→XPutImage |
| **Development** | [Custom Controls Guide](docs/development/custom-controls.md) | Subclassing `MacElement`, drawing Squircles &amp; Liquid Glass, wiring RK4 springs, integrating `MacLocalization`, and `RecordingCanvas` tests |
| **Help** | [FAQ &amp; Troubleshooting](docs/help/faq-and-troubleshooting.md) | `.NET 4.8` deployment checklist, NuGet packaging, 100K-row tuning, native clipboard/IME, Experimental Genie, GPU blacklist, Linux X11 packages &amp; HiDPI/CJK troubleshooting |

---

## Contributing, Governance & License

Contributions via Issues, Pull Requests, and documentation improvements are warmly welcome! Before submitting a PR, please ensure:

1. Strict compatibility across all 5 TFMs (`net48;net8.0;net9.0;net10.0;net11.0` — avoid APIs unavailable on `.NET 4.8` such as `Math.Clamp`, `Range`/`Index`, or `DateOnly`).
2. `dotnet build MacUI.Sharp.sln -p:TreatWarningsAsErrors=true` compiles with **0 warnings**, and all **2,065** cross-TFM unit tests pass.
3. All built-in control strings route through `MacLocalization.Current` and render cleanly across Classic / Liquid Glass and Light / Dark themes.

- **Contributing &amp; PR Guidelines**: [CONTRIBUTING.md](CONTRIBUTING.md)
- **Release Changelog**: [CHANGELOG.md](CHANGELOG.md)
- **Code of Conduct**: [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)
- **Security Policy**: [SECURITY.md](SECURITY.md)
- **Issues &amp; Feature Requests**: [GitHub Issues](https://github.com/xiaobai-Lethe/MacUI.Sharp/issues)
- **License**: Released under the **[MIT License](LICENSE)** — free for personal and commercial desktop software.
