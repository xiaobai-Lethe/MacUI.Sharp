<div align="center">

<img src="docs/public/logo.svg" alt="MacUI.Sharp Logo" width="76" />

# MacUI.Sharp

**A C# desktop UI framework bringing macOS visuals to Windows and Linux**

Supports both classic macOS Sequoia and macOS 26 Liquid Glass styles across `.NET Framework 4.8` and `.NET 8`–`.NET 11`.

<p>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml/badge.svg" alt="CI" />
  </a>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/docs.yml">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/docs.yml/badge.svg" alt="Docs" />
  </a>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.1-RC">
    <img src="https://img.shields.io/badge/Version-V0.1--RC-007AFF?style=flat-square" alt="Version V0.1-RC" />
  </a>
  <img src="https://img.shields.io/badge/.NET-4.8%20%7C%208%20%7C%209%20%7C%2010%20%7C%2011-34C759?style=flat-square" alt=".NET 4.8 - 11" />
  <img src="https://img.shields.io/badge/Controls-125-AF52DE?style=flat-square" alt="125 Controls" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-MIT-5856D6?style=flat-square" alt="MIT License" />
  </a>
</p>

[简体中文](README.md) · **English** · [Online Docs](https://xiaobai-lethe.github.io/MacUI.Sharp/) · [Controls Guide](docs/usage/controls-guide.md) · [Pro Controls & Genie](docs/usage/pro-controls-and-genie.md) · [Changelog](CHANGELOG.md) · [Contributing](CONTRIBUTING.md)

</div>

---

## Preview

<div align="center">
  <img src="docs/public/images/studio-overview-light.png" alt="MacUI.Sharp Demo Overview (Light Liquid Glass)" width="100%" />
  <p><sub>14-page interactive Studio Demo with live Chinese/English switching, Light/Dark modes, and 8 macOS accent colors</sub></p>
</div>

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/genie-effect.png" alt="Experimental Genie Minimize Effect" width="100%" /><br/>
      <sub><b>Experimental Genie Effect</b> · Curved minimize &amp; restore animation</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/prostudio-dark.png" alt="Code Editor, Property Grid & SVG Icons in Dark Mode" width="100%" /><br/>
      <sub><b>Dark Liquid Glass</b> · Code editor, shortcut recorder, property grid &amp; SVG icons</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/pickers-zh.png" alt="Localized Calendar, Clock & Color Picker" width="100%" /><br/>
      <sub><b>Date, Time &amp; Color Pickers</b> · Built-in localization, analog clock &amp; color wheel</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/charts-dark.png" alt="Vector Charts" width="100%" /><br/>
      <sub><b>Charts</b> · Line, area, bar, stacked bar, pie &amp; donut</sub>
    </td>
  </tr>
</table>

<details>
<summary>More screenshots (Light Pro Labs / Dark Workspace)</summary>
<br/>
<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/prostudio-light.png" alt="Pro & Experimental Labs (Light Mode)" width="100%" /><br/>
      <sub>Pro &amp; Experimental Labs (Light Mode)</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/workspace-dark.png" alt="Dock Workspace, File Dialog & Chat View" width="100%" /><br/>
      <sub>Docking workspace, file dialog &amp; chat view</sub>
    </td>
  </tr>
</table>
</details>

---

## Overview

MacUI.Sharp is a pure C# cross-platform desktop UI framework rendered with SkiaSharp on top of native Windows (Win32) and Linux (X11) windows, without wrapping third-party UI toolkits.

What's included:

- **Two macOS looks**: Switch live between classic macOS Sequoia and macOS 26 Liquid Glass, in Light or Dark mode, with 8 system accent colors.
- **125 ready-to-use controls**: Buttons, inputs, menus, `⌘K` command palette, date/time/color pickers, virtualized data grids and trees, charts, code editor, property grid, Finder-style column browser, SVG icons, and system tray support.
- **First-class CJK & localization**: Built-in English/Chinese switching (`MacLocalization`), real font text measurement and CJK line wrapping, plus native Win32 and Linux X11 IME support so candidate windows follow the text caret.
- **Low idle usage & safe rendering fallback**: Sleeps when the UI is idle; tries GPU acceleration first (ANGLE/D3D11 or OpenGL on Windows, EGL/GLX on Linux) and automatically falls back to CPU software rendering on buggy or virtualized GPU drivers.
- **Experimental Genie Effect**: Optional macOS-style curved minimize and restore animation that you can toggle right inside the Demo settings.

---

## Supported Environments

MacUI.Sharp targets these desktop platforms and .NET versions directly (no `netstandard2.0` shim):

| .NET Version | Windows | Linux | Notes |
| :--- | :---: | :---: | :--- |
| **`.NET Framework 4.8`** | ✅ Build & Run | 🔧 Cross-compile | Drop-in option for existing .NET Framework desktop apps |
| **`.NET 8`** (LTS) | ✅ | ✅ | Recommended LTS release |
| **`.NET 9`** | ✅ | ✅ | Fully tested |
| **`.NET 10`** (LTS) | ✅ | ✅ | Recommended for new apps |
| **`.NET 11`** | ✅ | ✅ | Tested against the latest SDK |

> Rendering automatically selects `ANGLE (D3D11) → WGL → CPU Software` on Windows and `EGL → GLX → CPU Software` on Linux, with a built-in driver blacklist for reliable display inside VMs and remote desktop sessions.

---

## Controls (125 Total)

See the [Online Docs](https://xiaobai-lethe.github.io/MacUI.Sharp/usage/controls-guide) or [Controls Guide](docs/usage/controls-guide.md) for code examples and property tables.

| Category | Count | Controls | Docs |
| :--- | :---: | :--- | :--- |
| **Window & Surfaces** | 14 | `MacWindowRoot` `MacTitleBar` `MacTrafficLights` `MacToolbar` `MacSidebar` `MacCard` `MacGlassPanel` `MacBorder` `MacGroupBox` `MacDivider` `MacExpander` `MacImage` `MacImagePreview` `MacWatermark` | [Guide](docs/usage/controls-guide.md) |
| **Layout & Scrolling** | 10 | `MacStackPanel` `MacGrid` `MacDockPanel` `MacWrapPanel` `MacUniformGrid` `MacViewbox` `MacResizablePane` `MacSplitView` `MacScrollViewer` `MacScrollBar` | [Guide](docs/usage/controls-guide.md) |
| **Buttons** | 13 | `MacPushButton` `MacIconButton` `MacToggleButton` `MacToggleButtonGroup` `MacSplitButton` `MacDropDownButton` `MacRepeatButton` `MacHyperlinkButton` `MacFloatButton` `MacBackButton` `MacHelpButton` `MacDisclosureButton` `MacStepper` | [Guide](docs/usage/controls-guide.md) |
| **Menus & Overlays** | 12 | `MacMenuBar` `MacContextMenu` `MacCommandPalette` `MacPopover` `MacPopup` `MacTooltip` `MacAlertDialog` `MacSheet` `MacDrawer` `MacToastManager` `MacNotificationCenter` `MacTourOverlay` | [Guide](docs/usage/menus-and-overlays.md) |
| **Selectors & Toggles** | 13 | `MacSwitch` `MacCheckBox` `MacRadioButton` `MacSegmentedControl` `MacPopUpButton` `MacComboBox` `MacEditableComboBox` `MacAutoCompleteBox` `MacMultiSelect` `MacCascader` `MacTagInput` `MacCheckBoxList` `MacTransfer` | [Guide](docs/usage/menus-and-overlays.md) |
| **Text & Inputs** | 11 | `MacLabel` `MacTextField` `MacSearchField` `MacTextArea` `MacNumericUpDown` `MacOtpInput` `MacKeyRecorder` `MacCodeEditor` `MacFileUploadDragger` `MacSearchHighlightText` `MacSelectableText` | [Guide](docs/usage/pro-controls-and-genie.md) |
| **Date, Time & Color** | 7 | `MacCalendar` `MacDatePicker` `MacDateRangePicker` `MacTimePicker` `MacColorWell` `MacColorPicker` `MacColorView` | [Guide](docs/usage/pickers-and-display.md) |
| **Feedback & Indicators** | 17 | `MacAlertBanner` `MacBadge` `MacTag` `MacAvatar` `MacAvatarGroup` `MacSkeleton` `MacEmptyState` `MacResultView` `MacProgressBar` `MacProgressRing` `MacCapacityIndicator` `MacSlider` `MacRangeSlider` `MacRatingIndicator` `MacRelevanceIndicator` `MacBatteryIndicator` `MacSignalIndicator` | [Guide](docs/usage/controls-guide.md) |
| **Navigation & Display** | 14 | `MacTabView` `MacListView` `MacBreadcrumb` `MacPagination` `MacSteps` `MacPageHeader` `MacCollapse` `MacDescriptions` `MacStatistic` `MacTimeline` `MacCarousel` `MacPipsPager` `MacMarkdownView` `MacSvgIcon` | [Guide](docs/usage/pickers-and-display.md) |
| **Grids, Trees & Charts** | 7 | `MacDataGrid` `MacTableView` `MacTreeView` `MacTreeDataGrid` `MacTreeSelect` `MacVirtualListView` `MacChart` | [Guide](docs/usage/enterprise-data-and-charts.md) |
| **Workspace & Pro** | 7 | `MacDockWorkspace` `MacColumnView` `MacPropertyGrid` `MacStatusBar` `MacFileDialogView` `MacChatView` `MacTrayIcon` *(Tray service)* | [Guide](docs/usage/pro-controls-and-genie.md) |

---

## Quick Start

### 1. Run the Studio Demo

Clone the repo and launch the 14-page demo with any installed .NET SDK:

```bash
git clone https://github.com/xiaobai-Lethe/MacUI.Sharp.git
cd MacUI.Sharp

# Launch in English with Dark Liquid Glass
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --lang en --theme dark

# Launch with the Experimental Genie Effect enabled and jump straight to Pro & Labs
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --lang en --genie --page prostudio

# Render a headless 2x Retina Genie snapshot without opening a window
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --lang en --screenshot-genie ./genie.png
```

### 2. Packages

Pre-built NuGet packages (`.nupkg` and `.snupkg`, package version `0.1.0-rc.1` for release `V0.1-RC`) are attached to each GitHub Release:

| Package | Responsibility |
| :--- | :--- |
| `MacUI.Sharp` | Core UI tree, layouts, themes, animations, data binding, localization, and all 125 controls |
| `MacUI.Sharp.Skia` | SkiaSharp renderer, path/blur caches, real font measurement, Genie mesh renderer, PNG exporter |
| `MacUI.Sharp.Win32` | Windows Win32 windowing, HiDPI, GPU/software presenters, IME, system tray, and Genie overlay |
| `MacUI.Sharp.Linux` | Linux X11 windowing, DPI, GPU/software presenters, XIM IME, system tray, and Genie overlay |

### 3. Minimal Example

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;

MacLocalization.Current.CurrentLanguage = MacLocalization.English;

using IPlatformHost host = PlatformInfo.IsWindows
    ? new Win32PlatformHost()
    : new LinuxPlatformHost();

var windowOptions = new MacWindowOptions
{
    Title = "Hello MacUI.Sharp",
    Width = 960,
    Height = 640,
    BorderlessCustomChrome = true,
    StartCentered = true
};

// Optional: enable the experimental Genie minimize/restore animation
windowOptions.TransitionOptions.MinimizeEffect = MacWindowMinimizeEffect.Genie;

using IPlatformWindow window = host.CreateWindow(windowOptions);

var root = new MacWindowRoot(
    MacTheme.Create(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue));
root.TitleBar.Title = "Hello MacUI.Sharp";

var darkSwitch = new MacSwitch(false, "Dark Mode");
darkSwitch.Toggled += isDark =>
    root.Theme = root.Theme.WithMode(isDark ? MacThemeMode.Dark : MacThemeMode.Light);

var previewBtn = new MacPushButton("Preview Genie Effect", MacButtonVariant.Primary);
previewBtn.Clicked += () => window.PlayMinimizeEffectPreview();

root.Content = new MacCard("Hello, MacUI.Sharp", "V0.1-RC Preview")
{
    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
        .AddRange(darkSwitch, previewBtn)
}.WithMargin(24f);

root.AttachPlatformWindow(window);
host.Run(window);
```

---

## Documentation

Browse the online documentation site at **https://xiaobai-lethe.github.io/MacUI.Sharp/**

- **Basics**: [Getting Started](docs/usage/getting-started.md) · [Theming, Liquid Glass & Localization](docs/usage/theming-and-liquid-glass.md) · [Migration Guide](docs/usage/migration-guide.md)
- **Controls**: [Controls Guide](docs/usage/controls-guide.md) · [Pro Controls & Genie Effect](docs/usage/pro-controls-and-genie.md) · [Data Binding & Popups](docs/usage/data-binding-and-popups.md) · [Menus & Overlays](docs/usage/menus-and-overlays.md) · [Pickers & Display](docs/usage/pickers-and-display.md) · [DataGrid, Trees & Charts](docs/usage/enterprise-data-and-charts.md)
- **Internals & Help**: [Architecture](docs/development/architecture.md) · [Platform Backends](docs/development/platform-backends.md) · [Custom Controls](docs/development/custom-controls.md) · [FAQ & Troubleshooting](docs/help/faq-and-troubleshooting.md)

---

## Building, Testing & Contributing

```bash
# Release build (warnings as errors)
dotnet build MacUI.Sharp.sln -c Release -p:TreatWarningsAsErrors=true

# Run unit tests across all 5 target frameworks (2,065 test runs)
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj -c Release --no-build
```

Issues and pull requests are welcome! Please read [CONTRIBUTING.md](CONTRIBUTING.md) and our [Code of Conduct](CODE_OF_CONDUCT.md) before opening a PR. To report a security vulnerability privately, see [SECURITY.md](SECURITY.md).

## License

Licensed under the [MIT License](LICENSE).
