# Getting Started

Get your first **MacUI.Sharp (`V1.0-BETA` / `1.0.0-beta.1`)** desktop app running on **Windows (Win32)** or **Linux (X11 & Native Wayland)** in five minutes—with Classic Sequoia and Liquid Glass visuals, 130+ controls, built-in `F12` DevTools, and full support for **`.NET Framework 4.8`** and **`.NET 8`–`.NET 11`**.

---

## 1. Fastest Start: Official `dotnet new` Templates

Install the official **`MacUI.Sharp.Templates`** package to scaffold a ready-to-run project complete with a Windows Per-Monitor V2 HiDPI manifest (`app.manifest`), `.NET Framework 4.8` configuration (`App.config`), `MacUI.Sharp.Desktop`, and `F12` DevTools prewired:

```bash
# Install the latest release templates (or pin the V1.0-BETA prerelease version)
dotnet new install MacUI.Sharp.Templates
dotnet new install MacUI.Sharp.Templates::1.0.0-beta.1

# Create a standard desktop app (defaults to net10.0)
dotnet new macui-app -n MyMacApp --lang en-US

# Or create an MVVM multi-window workbench app
dotnet new macui-mvvm -n MyStudioApp --lang en-US

# Optional: enable NativeAOT (.NET 8–11) or target .NET Framework 4.8
dotnet new macui-app -n MyFastApp --lang en-US --aot
dotnet new macui-mvvm -n MyLegacyApp -f net48 --lang en-US

# Run your app
cd MyMacApp
dotnet run
```

| Template Short Name | Best For | Common Options |
| :--- | :--- | :--- |
| **`macui-app`** | Standard desktop app with sidebar navigation, live theme/language switching, toasts, and `F12` DevTools | `-f`: `net48` / `net8.0` / `net9.0` / `net10.0` / `net11.0`<br>`--lang`: `en-US` / `zh-CN`<br>`--aot`: enables `PublishAot=true` (`.NET 8–11`) |
| **`macui-mvvm`** | Multi-window MVVM app using `MacBindableObject`, command bindings, and native file dialogs | Same as above |

To uninstall the template pack later, run `dotnet new uninstall MacUI.Sharp.Templates`.

---

## 2. Add MacUI.Sharp to Any C# Project

Prefer starting from scratch? Create a console project and install the single all-in-one **`MacUI.Sharp.Desktop`** package (`1.0.0-beta.1`), which bundles the core UI library, the SkiaSharp graphics API, and both the Windows (Win32) and Linux (X11 / Native Wayland) platform backends:

```bash
dotnet new console -n MyMacApp
cd MyMacApp
dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1
```

Update `MyMacApp.csproj` so Windows hides the console window (`WinExe`) and 64-bit native libraries always resolve cleanly on `net48`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <!-- Single or multi-target any combination of: net48;net8.0;net9.0;net10.0;net11.0 -->
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <Prefer32Bit>false</Prefer32Bit>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="MacUI.Sharp.Desktop" Version="1.0.0-beta.1" />
  </ItemGroup>

  <!-- Only needed if targeting net48 (allows building net48 on Windows and Linux without the Developer Pack) -->
  <ItemGroup Condition="'$(TargetFramework)' == 'net48'">
    <PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net48" Version="1.0.3" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

::: tip Modular Packages (Optional)
If you only target one OS or want headless CI testing, you can also reference individual packages at version `1.0.0-beta.1`: `MacUI.Sharp`, `MacUI.Sharp.Skia`, `MacUI.Sharp.Win32`, `MacUI.Sharp.Linux`, and `MacUI.Sharp.Headless`. See [NativeAOT & Packaging](/en/development/nativeaot-and-packaging) for the full package matrix.
:::

---

## 3. Write Your First Window with `MacDesktopApp.Create().UseDevTools(MacKey.F12)`

Replace `Program.cs` with the snippet below. **`MacDesktopApp.Create()`** registers the Win32 or Linux backend automatically with **zero runtime reflection** (fully compatible with `.NET 4.8`, JIT, IL trimming, and NativeAOT), and **`.UseDevTools(MacKey.F12)`** attaches the built-in in-app inspector overlay:

```csharp
using System;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MyMacApp;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        bool preferWayland = Array.Exists(
            args,
            arg => string.Equals(arg, "--wayland", StringComparison.OrdinalIgnoreCase));

        MacDesktopApp.Create()
            .UseDevTools(MacKey.F12)
            .UseTitle("MyMacApp", "MacUI.Sharp V1.0-BETA")
            .UseSize(980, 640, minWidth: 680, minHeight: 440)
            .WithMaxWindowSize(1600, 1000)
            .WithSnapLayoutHitTest(true)
            .UseHighDpi(true)
            .UseTextRendering(MacTextRenderingMode.Auto)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .WithLiquidGlassRefraction(true, 0.35f)
            .UseLanguage(MacLocalization.English)
            .PreferWayland(preferWayland)
            .UseSidebar(_ =>
            {
                var sidebar = new MacSidebar()
                    .AddItem(new MacSidebarItem("home", "Overview", MacIconGlyph.Overview, Section: "Workspace"))
                    .AddItem(new MacSidebarItem("style", "Appearance", MacIconGlyph.Palette, Badge: "BETA", Section: "Workspace"))
                    .AddItem(new MacSidebarItem("settings", "Preferences", MacIconGlyph.Settings, Section: "System"));
                sidebar.SelectedId = "home";
                return sidebar;
            })
            .UseContent(root =>
            {
                var greeting = new MacLabel("Hello, MacUI.Sharp!", MacTypographyRole.LargeTitle);
                var backendInfo = new MacLabel(
                    $"Active graphics API: {root.ActiveBackendLabel} · Press F12 for DevTools",
                    MacTypographyRole.Callout)
                {
                    IsSecondary = true
                };

                int count = 0;
                var countLabel = new MacLabel("Clicks: 0", MacTypographyRole.Body);

                var actionBtn = new MacPushButton("Click +1", MacButtonVariant.Primary)
                {
                    Icon = MacIconGlyph.Sparkles
                }.WithTooltip("Increment the counter and show a toast");

                actionBtn.Clicked += () =>
                {
                    count++;
                    countLabel.Text = $"Clicks: {count}";
                    MacMessage.Success($"Clicked {count} time(s)");
                };

                var darkSwitch = new MacSwitch(false, "Dark Mode");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

                var glassSwitch = new MacSwitch(true, "Liquid Glass");
                glassSwitch.Toggled += isGlass =>
                    MacConfig.SetVisualStyle(isGlass ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);

                var card = new MacCard("Interactive Playground", "Toggle Dark Mode or Liquid Glass live across the window")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 14f)
                        .AddRange(
                            countLabel,
                            new MacStackPanel(MacOrientation.Horizontal, 14f)
                            {
                                VerticalChildAlignment = MacVerticalAlignment.Center
                            }.AddRange(actionBtn, darkSwitch, glassSwitch))
                };

                return new MacScrollViewer
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 16f)
                        .AddRange(greeting, backendInfo, card)
                        .WithPadding(24f)
                };
            })
            .Run();
    }
}
```

Run the exact same code on Windows or Linux:

```bash
# Windows (Win32) or Linux (X11)
dotnet run

# Linux Wayland session — opt into the Native Wayland backend (falls back to X11 if unavailable)
dotnet run -- --wayland
```

Once the window opens, press **`F12`** at any time to toggle the built-in DevTools overlay—inspect the visual tree, pick elements on canvas, visualize layout bounds and dirty rects, or browse the accessibility tree with zero reflection.

::: info Why keep `[STAThread]` on `Main`?
Windows native file/folder pickers (COM `IFileOpenDialog`), clipboard access, and OLE drag-and-drop require a Single-Threaded Apartment (STA). `[STAThread]` is safely ignored on Linux, so one entry point works cleanly everywhere.
:::

---

## 4. Supported Platforms, TFMs & Automatic Graphics API Selection

MacUI.Sharp targets **Windows (Win32)** and **Linux (X11 & Native Wayland)** across all five supported target frameworks:

| Target Framework | Windows (Win32) | Linux (X11 & Native Wayland) | NativeAOT / Trimming |
| :--- | :---: | :---: | :---: |
| **`.NET Framework 4.8`** (`net48`) | Build & Run | Build only (via ReferenceAssemblies) | N/A (JIT) |
| **`.NET 8`** (`net8.0`, LTS) | Build & Run | Build & Run | Supported |
| **`.NET 9`** (`net9.0`) | Build & Run | Build & Run | Supported |
| **`.NET 10`** (`net10.0`, LTS) | Build & Run | Build & Run | Supported |
| **`.NET 11`** (`net11.0`) | Build & Run | Build & Run | Supported |

### Prerequisites

- **Windows 10 / 11 (Win32)**: Install a `.NET 8`–`11` SDK to build any target (including `net48`). Running `net48` builds uses the built-in Windows .NET Framework 4.8 runtime.
- **Linux (Ubuntu / Debian / Fedora / Arch)**: Install a `.NET 8`–`11` SDK plus standard desktop libraries (`libx11-6` for X11 or `libwayland-client0` for Native Wayland, `libfontconfig1`, `libfreetype6`, `libegl1` / `libgl1`, and system fonts). See [FAQ & Troubleshooting](/en/help/faq-and-troubleshooting) for distro-specific install commands.

### Automatic Graphics API Probing & Self-Healing

You never need to manually wire GPU backends. MacUI.Sharp probes the fastest available graphics API and recovers automatically from device resets or software/VM drivers (`llvmpipe`, `SVGA3D`, `Microsoft Basic Render Driver`):

- **Windows (Win32)**: `ANGLE (Direct3D 11)` → `WGL (OpenGL)` → CPU software rasterizer (optional Vulkan probe), with automatic `EGL_CONTEXT_LOST` recovery.
- **Linux (X11 / Native Wayland)**: X11 defaults to `EGL` → `GLX` → CPU software rasterizer; enabling `PreferWayland(true)` (or `--wayland`) inside a Wayland session uses `WaylandEgl` → `WaylandShm` and falls back seamlessly to X11 if needed.

### NativeAOT in Two Lines (`.NET 8–11`)

Add `<PublishAot>true</PublishAot>` to your `.csproj` (or scaffold with `dotnet new macui-app --aot`) and publish a self-contained native executable—ILLink/NativeAOT automatically trims away the unused OS backend:

```bash
# Windows x64 NativeAOT
dotnet publish -c Release -r win-x64

# Linux x64 NativeAOT
dotnet publish -c Release -r linux-x64
```

Read [NativeAOT & Packaging](/en/development/nativeaot-and-packaging) for full trimming, packaging, and single-file deployment guidance.

---

## 5. Run the Official Demo & `MacNotes` Sample App

Clone the repository to explore two complete sample applications:

![MacUI.Sharp 14-page Demo in Light Liquid Glass](/images/studio-overview-light.png)

```bash
git clone https://github.com/xiaobai-Lethe/MacUI.Sharp.git
cd MacUI.Sharp
```

### 5.1 14-Page Interactive Control Gallery (`samples/MacUI.Sharp.Demo`)

Showcases all **130+ controls**, 342 built-in vector icons, Classic Sequoia vs. Liquid Glass, 8 accent colors, experimental Genie minimize animations, and live bilingual switching:

```bash
# Launch the 14-page Demo in English (-f supports net48 / net8.0 / net9.0 / net10.0 / net11.0)
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en

# Start in Dark Liquid Glass on the Pro Studio page with F12 DevTools open
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --theme dark --style glass --page prostudio --devtools

# Run on Linux Native Wayland
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --wayland

# Export a headless 2x Retina PNG screenshot without opening a window
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --theme dark --style glass --page overview --screenshot out/showcase.png
```

| CLI Flag | Values | Purpose |
| :--- | :--- | :--- |
| `--lang` | `en` \| `zh` | Initial UI language |
| `--theme` | `light` \| `dark` | Initial color mode |
| `--style` | `glass` \| `classic` | Liquid Glass or Classic Sequoia visual style |
| `--accent` | `blue` \| `purple` \| `pink` \| `red` \| `orange` \| `yellow` \| `green` \| `graphite` | Initial system accent color |
| `--page` | `overview` \| `prostudio` \| `buttons` \| `inputs` \| `menus` \| `selectors` \| `pickers` \| `feedback` \| `navigation` \| `datagrid` \| `charts` \| `workspace` \| `layouts` \| `glass` | Open directly to a specific gallery page |
| `--devtools` | flag | Enable and immediately open the built-in `F12` DevTools overlay |
| `--wayland` | flag (Linux) | Prefer the Native Wayland backend inside a Wayland desktop session |
| `--genie` / `--scale-effect` | flag | Pre-enable experimental Genie or Scale window minimize animations |
| `--perf-mode` / `--fps` / `--show-hud` | `high`/`balanced`/`powersaver`, `auto`/`unlimited`/`60`… | Configure performance tier, animation frame limit, or live FPS HUD |
| `--software` / `--screenshot <file.png>` | flag / path | Force CPU software rendering / export an offscreen 2x PNG and exit |

### 5.2 NativeAOT-Verified Reference App: `MacNotes` (`samples/MacNotes`)

Want to see how a real desktop productivity app is structured and verified for NativeAOT with MacUI.Sharp? Run **`MacNotes`**, a 3-pane Apple Notes–style Markdown notes studio:

```bash
# Run MacNotes interactively on .NET 10 (also supports net48 / net8.0 / net9.0 / net11.0)
dotnet run --project samples/MacNotes/MacNotes.csproj -f net10.0
```

`samples/MacNotes` serves as an end-to-end, **NativeAOT-verified** architectural blueprint (`IsTrimmable=true`, `IsAotCompatible=true`, verified under `PublishAot=true` with zero warnings) demonstrating:

- **3-pane desktop layout**: folder and tag sidebar, searchable notes list, and split Markdown editor with live syntax-highlighted `MacMarkdownView` preview.
- **Clean MVVM & undo history**: decoupled view models with `MacUndoHistory` for granular undo/redo.
- **Custom OKLCH themes & live bilingual UI**: runtime theme customization and instant English / Simplified Chinese switching.
- **Reflection-free JSON auto-save & multi-window pop-out**: AOT/trim-safe local persistence plus popping individual notes into independent secondary windows.
- **Built-in `F12` DevTools, 5-TFM headless E2E & 500-cycle soak verification**: verified across `net48` through `net11.0` with `MacUI.Sharp.Headless` end-to-end tests and the 500-cycle leak/stress & soak verification suite (introduced in `V0.9-RC4`) covering repeated window lifecycles, theme/style switching, virtualized scrolling, and offscreen rendering stability.

---

## 6. Essential `MacAppBuilder` Options

| Fluent Method | What It Configures |
| :--- | :--- |
| `UseDevTools(MacKey.F12, configure?)` | Attaches the zero-reflection in-app DevTools inspector toggled by `F12` |
| `UseTitle(title, subtitle?)` / `UseSize(w, h, minW?, minH?)` | Window title, subtitle, initial DIP dimensions, and minimum size constraints |
| `WithMaxWindowSize(maxW, maxH)` | Maximum logical window size (`0` = unbounded), mapped to Win32, X11, and Wayland constraints |
| `WithSnapLayoutHitTest(bool)` | Enables native Windows 11 Snap Layouts on hover over the green traffic-light button (no-op on Linux) |
| `UseTheme(mode, style, accent)` / `FollowSystemTheme(bool)` | Sets initial appearance or tracks OS Light/Dark preference automatically |
| `WithLiquidGlassRefraction(bool, strength?)` | Enables and tunes Liquid Glass SkSL optical edge refraction (`0.0f`–`1.0f`, default `0.35f`) |
| `UseBackdrop(MacWindowBackdropType)` / `UseIcon(MacImageSource)` | Configures Windows 11 Mica/Acrylic/Tabbed or Linux blur backdrops and taskbar icon |
| `UseHighDpi(bool)` / `UseTextRendering(MacTextRenderingMode)` | Per-Monitor V2 DPI scaling and ClearType / grayscale crisp text rendering |
| `UsePerformanceMode(...)` / `UseFrameRateMode(...)` / `UseUnlimitedFrameRate(bool)` | Selects `HighQuality`, `Balanced`, or `PowerSaver` profiles and animation FPS caps (idle windows always sleep at 0 FPS) |
| `UseMinimizeEffect(...)` / `UseMaximizeEffect(...)` | Enables experimental `Genie` or `Scale` window transition animations |
| `PreferWayland(bool)` / `UseSoftwareRenderer(bool)` | Opts into Linux Native Wayland or forces CPU software rasterization for troubleshooting |
| `OnClosing(...)` / `UseHotkey(...)` / `ConfigureWindow(...)` | Intercepts window close, registers shortcuts, or accesses `IPlatformWindow` before the event loop starts |

---

## Next Steps

- **[130+ Controls Guide](/en/usage/controls-guide)** — Browse every control family, layout container, and fluent builder pattern.
- **[Theming & Liquid Glass](/en/usage/theming-and-liquid-glass)** — Customize Classic Sequoia, Liquid Glass refraction, OKLCH palettes, and bilingual dictionaries.
- **[Headless Testing & F12 DevTools](/en/usage/headless-and-devtools)** — Write display-free CI UI tests with `MacUI.Sharp.Headless` and debug live layouts with `F12` DevTools.
- **[NativeAOT & Packaging](/en/development/nativeaot-and-packaging)** — Publish trimmed and NativeAOT binaries and understand all 7 official NuGet packages.
- **[Platforms & Accessibility](/en/development/platforms-and-accessibility)** — Deep dive into Windows (Win32), Linux (X11 & Native Wayland), UIA, and AT-SPI2.
- **[FAQ & Troubleshooting](/en/help/faq-and-troubleshooting)** — Solve Linux runtime library setup, GPU fallback, font configuration, and deployment questions.
