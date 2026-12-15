---
layout: home
title: MacUI.Sharp
titleTemplate: Apple-Inspired C# Desktop UI Framework for Windows & Linux

hero:
  name: MacUI.Sharp
  text: Apple-Inspired C# Desktop UI for Windows & Linux
  tagline: Bring Classic Sequoia and Liquid Glass aesthetics to Windows (Win32) and Linux (X11 & Native Wayland) with 130+ native-feeling controls, .NET 4.8 through .NET 11 support, NativeAOT readiness, MacUI.Sharp.Headless, built-in F12 DevTools, and the NativeAOT-verified MacNotes studio.
  image:
    src: /images/studio-overview-light.png
    alt: MacUI.Sharp 14-page bilingual workbench showcase
  actions:
    - theme: brand
      text: Get Started →
      link: /en/usage/getting-started
    - theme: alt
      text: Browse 130+ Controls
      link: /en/usage/controls-guide
    - theme: alt
      text: Headless & F12 DevTools
      link: /en/usage/headless-and-devtools
    - theme: alt
      text: NativeAOT & Packaging
      link: /en/development/nativeaot-and-packaging
    - theme: alt
      text: GitHub Repository
      link: https://github.com/xiaobai-Lethe/MacUI.Sharp

features:
  - icon: ✦
    title: Classic Sequoia & Liquid Glass
    details: Switch seamlessly at runtime between Classic Sequoia frosted surfaces and macOS 26–inspired Liquid Glass with SkSL optical edge refraction, Light/Dark modes, custom OKLCH palettes, and 8 system accent colors.
  - icon: ❖
    title: 130+ Native-Feeling Controls & 342 Vector Icons
    details: Everything from buttons, pickers, popovers, and declarative forms to 100K-row virtualized data grids, 11 chart types, code editor, property grid, MacWebView, MacMarkdownView, and native system tray icons.
  - icon: ⌘
    title: Windows (Win32) & Linux (X11 / Native Wayland)
    details: One single MacUI.Sharp.Desktop install delivers Win32 Mica/Acrylic, Windows 11 Snap Layouts, OLE/Xdnd drag-and-drop, native Wayland EGL/SHM with XDG Portals, and full UIA / AT-SPI2 accessibility.
  - icon: ⬡
    title: .NET 4.8 & .NET 8–11 + NativeAOT Ready
    details: Ship one codebase across net48, net8.0, net9.0, net10.0, and net11.0. Zero-reflection MacDesktopApp.Create() and samples/MacNotes compile cleanly under PublishAot=true and IL trimming with zero warnings.
  - icon: ◈
    title: MacUI.Sharp.Headless & Built-in F12 DevTools
    details: Run deterministic CI UI tests, golden PNG snapshot diffs, and the 500-cycle leak/stress & soak verification suite without a display server using MacUI.Sharp.Headless, or press F12 live for zero-reflection visual, layout, and accessibility inspection.
  - icon: ⚡
    title: NativeAOT-Verified MacNotes & 0% Idle Overhead
    details: Explore both the modular 14-page Demo and the NativeAOT-verified MacNotes reference app—a 3-pane Markdown studio with MVVM, reflection-free auto-save, and multi-window pop-out—powered by on-demand rendering that sleeps at 0 FPS when idle.
---

<script setup>
import { withBase } from 'vitepress'
</script>

<section class="macui-home-section">
  <div class="macui-section-header">
    <span class="macui-eyebrow">Live Renders</span>
    <h2 class="macui-section-title">Rendered Directly by MacUI.Sharp</h2>
    <p class="macui-section-desc">
      Every screenshot below is captured straight from MacUI.Sharp's Skia graphics API—showcasing Light and Dark Liquid Glass, enterprise data controls, workspace layouts, and the experimental Genie minimize effect.
    </p>
  </div>
  <div class="macui-gallery">
    <a class="macui-card macui-card-wide" :href="withBase('/en/usage/controls-guide')">
      <div class="macui-card-media">
        <img :src="withBase('/images/genie-effect.png')" alt="MacUI.Sharp experimental Genie minimize effect" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">V1.0-BETA (1.0.0-beta.1) · API Frozen · 130+ Controls &amp; MacNotes</span>
        <h3 class="macui-card-title">Experimental Genie Effect, Pro Controls &amp; 342 Vector Icons</h3>
        <p class="macui-card-desc">
          Smooth S-curve window minimize and restore animations paired with production desktop controls including a code editor with find/replace, property grid, embedded web view, dockable workspace, and system tray integration.
        </p>
        <span class="macui-card-link">Explore the 130+ controls guide →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/en/usage/theming-and-liquid-glass')">
      <div class="macui-card-media">
        <img :src="withBase('/images/prostudio-dark.png')" alt="Dark Mode Liquid Glass workbench" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">Dark Mode · Liquid Glass</span>
        <h3 class="macui-card-title">Instant Light / Dark &amp; Liquid Glass Switching</h3>
        <p class="macui-card-desc">
          Every control adapts automatically across open windows with OKLCH color tokens, optical edge refraction, and live bilingual localization.
        </p>
        <span class="macui-card-link">Learn about theming &amp; Liquid Glass →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/en/usage/headless-and-devtools')">
      <div class="macui-card-media">
        <img :src="withBase('/images/workspace-dark.png')" alt="Multi-pane workspace, command palette, and overlays" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">Headless SDK · F12 DevTools</span>
        <h3 class="macui-card-title">Deterministic CI Testing &amp; In-App F12 Inspector</h3>
        <p class="macui-card-desc">
          Test pointer, keyboard, IME, virtual clocks, and 500-cycle leak/stress &amp; soak suites headlessly in CI, or toggle the zero-reflection F12 overlay to inspect layout bounds, dirty rects, and accessibility trees live.
        </p>
        <span class="macui-card-link">Read Headless &amp; DevTools guide →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/en/usage/controls-guide')">
      <div class="macui-card-media">
        <img :src="withBase('/images/charts-dark.png')" alt="Virtualized data grids, trees, and vector charts" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">Enterprise Data &amp; Charts</span>
        <h3 class="macui-card-title">Virtualized Grids, Tree Views &amp; 11 Chart Types</h3>
        <p class="macui-card-desc">
          Scroll smoothly through 100K+ rows with frozen columns, Shift multi-column sorting, and inline IME editing alongside interactive charts with dual-Y axes and zoom/pan.
        </p>
        <span class="macui-card-link">View data &amp; chart controls →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/en/development/platforms-and-accessibility')">
      <div class="macui-card-media">
        <img :src="withBase('/images/pickers-zh.png')" alt="Localized calendar, clock, and color pickers" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">Win32 · X11 / Wayland · A11y</span>
        <h3 class="macui-card-title">Native OS Integration &amp; Full Screen-Reader Support</h3>
        <p class="macui-card-desc">
          Per-Monitor V2 HiDPI, native file dialogs, rich clipboard and drag-and-drop, localized pickers, and Windows UIA + Linux AT-SPI2 coverage across all 130+ controls.
        </p>
        <span class="macui-card-link">Explore platforms &amp; accessibility →</span>
      </div>
    </a>
  </div>
</section>

<section class="macui-home-section">
  <div class="macui-section-header">
    <span class="macui-eyebrow">Quick Start</span>
    <h2 class="macui-section-title">Up and Running in Under a Minute</h2>
    <p class="macui-section-desc">
      Scaffold a new app with the official <code>dotnet new</code> templates, or clone the repository to launch the 14-page Demo and the NativeAOT-verified <code>MacNotes</code> Markdown studio on Windows or Linux.
    </p>
  </div>
  <div class="macui-quickstart-box">

```bash
# Option 1: Scaffold a brand-new desktop app with official templates
dotnet new install MacUI.Sharp.Templates::1.0.0-beta.1
dotnet new macui-app -n MyMacApp --lang en-US
cd MyMacApp && dotnet run

# Option 2: Clone and run the 14-page Demo or the NativeAOT-verified MacNotes reference app
git clone https://github.com/xiaobai-Lethe/MacUI.Sharp.git
cd MacUI.Sharp

# Launch the 14-page Demo in English with F12 DevTools open (net48 / net8.0–net11.0)
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --devtools

# Launch MacNotes — the NativeAOT-verified 3-pane Apple Notes–style Markdown studio
dotnet run --project samples/MacNotes/MacNotes.csproj -f net10.0
```

  <div class="macui-quickstart-actions">
    <a class="macui-pill-link primary" :href="withBase('/en/usage/getting-started')">5-Minute Quickstart →</a>
    <a class="macui-pill-link secondary" :href="withBase('/en/usage/theming-and-liquid-glass')">Theming &amp; Liquid Glass</a>
    <a class="macui-pill-link secondary" :href="withBase('/en/usage/headless-and-devtools')">Headless &amp; F12 DevTools</a>
    <a class="macui-pill-link secondary" :href="withBase('/en/development/nativeaot-and-packaging')">NativeAOT &amp; Packaging</a>
    <a class="macui-pill-link secondary" :href="withBase('/en/development/platforms-and-accessibility')">Platforms &amp; Accessibility</a>
    <a class="macui-pill-link secondary" :href="withBase('/en/help/faq-and-troubleshooting')">FAQ &amp; Troubleshooting</a>
  </div>
  </div>
</section>
