# Changelog

All notable changes to **MacUI.Sharp** are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [Unreleased]

- Ongoing visual polish, documentation expansions, and community feedback refinements toward `1.0.0` GA.

---

## [1.0.0-rc.1] - 2026-12-13

First public Release Candidate of **MacUI.Sharp** — a photorealistic, cross-platform Apple macOS desktop UI framework in pure C# for **Windows (Win32)** and **Linux (X11)** across **5 Target Frameworks** (`net48`, `net8.0`, `net9.0`, `net10.0`, `net11.0`).

### Added

#### Modular NuGet Packages & Strict 5-TFM Architecture
- Published 4 modular packages targeting `net48;net8.0;net9.0;net10.0;net11.0` with portable `.snupkg` symbols and zero compiler warnings:
  - `MacUI.Sharp`: Core UI tree, layout engine, theming, animations, reactive binding, localization, and full control suite.
  - `MacUI.Sharp.Skia`: Hardware-accelerated & software SkiaSharp rendering backend, Apple G2 Squircle path builder, backdrop blur, font/image caches, and 2x Retina PNG exporter.
  - `MacUI.Sharp.Win32`: Native Windows Win32 frameless window chrome, Per-Monitor V2 HiDPI, GPU presenter pipeline, `IMM32` IME, system tray, and Genie Effect window animator.
  - `MacUI.Sharp.Linux`: Native Linux X11 frameless window chrome, DPI scaling, GPU presenter pipeline, `XIM` IME, system tray, and Genie Effect window animator.

#### Dual macOS Visual Generations & Design System
- **Classic (macOS Sequoia)** and **Liquid Glass (macOS 26 Tahoe)** dual visual generations with live hot-switching, real-time backdrop blur, specular rim lighting, and crisp borders.
- **Light & Dark Appearance Modes** paired with **8 OKLCH perceptually uniform Apple Accent Colors** (`Blue`, `Purple`, `Pink`, `Red`, `Orange`, `Yellow`, `Green`, `Graphite`) powered by `OklchColorMath`.
- **Apple G2 Continuous-Curvature Squircles** (`SquirclePathBuilder`) and **RK4 Spring Physics** (`SpringAnimation` / `MacSprings`).
- **Built-in Bilingual Localization (`MacLocalization`)**: Full `zh-CN` (Simplified Chinese) and `en-US` (English) support across all built-in controls and system chrome with live language switching.

#### 125 macOS Controls & 13 Core Infrastructure Engines
- **125 native-feel macOS UI controls and layout containers** organized across 12 categories:
  1. Window Chrome & Surfaces (`MacWindowRoot`, `MacTitleBar`, `MacTrafficLights`, `MacToolbar`, `MacSidebar`, `MacCard`, `MacGlassPanel`, `MacBorder`, `MacGroupBox`, `MacDivider`, `MacExpander`, `MacImage`, `MacImagePreview`, `MacWatermark`, etc.)
  2. Layout & Scroll Containers (`MacStackPanel`, `MacGrid`, `MacDockPanel`, `MacWrapPanel`, `MacUniformGrid`, `MacViewbox`, `MacResizablePane`, `MacScrollViewer`, `MacScrollBar`, etc.)
  3. Button Family (`MacPushButton`, `MacIconButton`, `MacToggleButton`, `MacToggleButtonGroup`, `MacSplitButton`, `MacDropDownButton`, `MacRepeatButton`, `MacHyperlinkButton`, `MacFloatButton`, `MacBackButton`, `MacHelpButton`, `MacDisclosureButton`, `MacStepper`)
  4. Menus, Spotlight & Overlays (`MacMenuBar`, `MacContextMenu`, `MacCommandPalette`, `MacPopover`, `MacPopup`, `MacTooltip`, `MacAlertDialog`, `MacSheet`, `MacDrawer`, `MacToastManager`, `MacNotificationCenter`, `MacTourOverlay`)
  5. Inputs, Editors & Forms (`MacTextField`, `MacPasswordBox`, `MacSearchField`, `MacTextArea`, `MacNumericUpDown`, `MacTokenField`, `MacOtpInput`, `MacCodeEditor`, `MacMarkdownView`, `MacFormItem`, etc.)
  6. Selectors & Checkables (`MacCheckBox`, `MacRadioButton`, `MacSwitch`, `MacSegmentedControl`, `MacComboBox`, `MacPopUpButton`, `MacTag`, `MacChipGroup`, `MacTransferList`, etc.)
  7. Pickers & Sliders (`MacSlider`, `MacRangeSlider`, `MacRating`, `MacDatePicker`, `MacTimePicker`, `MacCalendar`, `MacColorPicker`, `MacColorWell`, `MacFilePicker`, etc.)
  8. Enterprise Data Controls (`MacDataGrid`, `MacTreeView`, `MacListView`, `MacColumnBrowser`, `MacPropertyGrid`, `MacPagination`, `MacKanbanBoard`, etc.)
  9. Data Visualization & Charts (`MacLineChart`, `MacBarChart`, `MacAreaChart`, `MacPieChart`, `MacRadarChart`, `MacSparkline`, `MacGauge`, `MacHeatmap`, etc.)
  10. Navigation & Workspace (`MacTabView`, `MacBreadcrumb`, `MacSteps`, `MacDock`, `MacStatusBar`, `MacSplitView`, `MacMdiWorkspace`, etc.)
  11. Feedback, Progress & Status (`MacProgressBar`, `MacProgressRing`, `MacActivityIndicator`, `MacBadge`, `MacAvatar`, `MacSkeleton`, `MacEmptyState`, `MacBanner`, `MacTimeline`, etc.)
  12. Pro Studio & Media (`MacAudioWaveform`, `MacVideoScrubber`, `MacNodeCanvas`, `MacRuler`, `MacMinimap`, `MacTrayIcon`, etc.)
- **13 Core Infrastructure Engines**: `MacObservableProperty<T>`, `MacObservableList<T>`, `IMacCommand`/`MacRelayCommand`, `MacValidator<T>`, `MacPopupLayer`/`PopupPositioner`, `MacVirtualizingViewport`, `MacSelectionModel`, `IMacClipboard`, `MacTextSelection`/`MacUndoRedoStack<T>`, `MacImageSource`, `SpringAnimation`/`MacSprings`, `OklchColorMath`/`MacTheme`, and `MacFluentExtensions`.

#### P0 Rendering, Text Measurement, Input & Platform Milestones
- **On-Demand Event-Driven Rendering**: Dirty-tree invalidation (`InvalidateVisual`) renders frames only when visual state or active spring animations change, reducing idle CPU/GPU consumption to near zero.
- **Bounded LRU Skia Resource Caches**: `SkiaResourceCaches`, `SkiaTypefaceCache`, and `SkiaImageCache` reuse `SKTypeface`, `SKFont`, `SKPaint`, shaders, and decoded bitmaps under strict memory bounds to eliminate per-frame allocations and native leaks.
- **Real `SKFont` CJK / Latin / Emoji Measurement**: `SkiaTextMeasurer` measures exact shaped glyph bounds across CJK, Latin, and Emoji scripts for pixel-accurate layout, ellipsis truncation, caret hit-testing, and text selection.
- **Native Win32 (`IMM32`) & Linux X11 (`XIM`) IME Support**: Full composition underline rendering, live candidate-window caret anchoring, and committed CJK text routing in text inputs and editors.
- **Bidirectional Smooth Scrolling**: `MacScrollViewer` supports both vertical and horizontal wheel/trackpad scrolling, Shift+Wheel horizontal navigation, and momentum/overlay Apple scrollbars.
- **Cross-Platform System Tray (`MacTrayIcon`)**: Native Windows `Shell_NotifyIconW` (`Win32TrayIcon`) and Linux X11/StatusNotifier (`LinuxTrayIcon`) integration with tooltip, click, and context menu events.
- **Automatic GPU Backend Selection & Driver Blacklisting**:
  - Windows (`Win32PresenterFactory`): ANGLE EGL (D3D11) → Win32 WGL → Vulkan probe → GDI DIBSection CPU software fallback.
  - Linux (`X11PresenterFactory`): EGL → GLX → Vulkan probe → `XPutImage` CPU software fallback.

#### Experimental macOS Genie Effect
- Real-time cubic-Bezier funnel curve & horizontal/vertical-slice mesh warp minimize/restore window transition (`MacGenieEffectRenderer`, `Win32GenieAnimator`, `X11GenieAnimator`) alongside macOS Scale effect (`--genie` / `--scale-effect`), with headless 2x Retina snapshot support (`--screenshot-genie`).

#### 14-Page Bilingual Studio Demo (`MacUI.Sharp.Demo`)
- Interactive 14-category panoramic showcase covering all 125 controls (`overview`, `prostudio`, `buttons`, `inputs`, `menus`, `selectors`, `pickers`, `feedback`, `navigation`, `datagrid`, `charts`, `workspace`, `layouts`, `glass`) with live Classic/Liquid Glass, Light/Dark, Accent, Language (`zh`/`en`), and Genie Effect switching.
- Headless **2x Retina PNG Snapshot Exporter** (`--screenshot`, `--screenshot-all`, `--screenshot-genie`) via `SkiaSnapshotExporter`.

#### Testing, Documentation & Community Governance
- **2,065 Automated Unit Test Executions**: 413 xUnit v3 tests running on Microsoft.Testing.Platform across all 5 TFMs (`net48`, `net8.0`, `net9.0`, `net10.0`, `net11.0`).
- **Official VitePress Online Wiki**: Published to <https://xiaobai-Lethe.github.io/MacUI.Sharp/> with Getting Started, 125+ Controls Encyclopedia, Liquid Glass & Theming, Architecture, Platform Backends, Migration Guide, and FAQ.
- **GitHub Community & Automation**: Bilingual Issue/PR templates, Dependabot configuration, Contributor Covenant v2.1, Security Policy, and GitHub Actions CI/Docs/Release workflows.

[Unreleased]: https://github.com/xiaobai-Lethe/MacUI.Sharp/compare/v1.0.0-rc.1...HEAD
[1.0.0-rc.1]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/v1.0.0-rc.1
