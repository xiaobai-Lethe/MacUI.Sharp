# NativeAOT, Packaging & API Stability

This guide covers the packaging, multi-targeting, ahead-of-time compilation, and public API governance model of **MacUI.Sharp `V1.0-BETA` (`1.0.0-beta.1`)**—including its 7 official NuGet packages, strict 5-TFM matrix (`net48;net8.0;net9.0;net10.0;net11.0`), Windows (Win32) and Linux (X11 / Native Wayland) platform boundaries, zero-reflection NativeAOT & IL trimming design, SemVer 2.0 public API freeze & stability guarantees, package validation gates, the 500-cycle leak/stress & soak verification suite, and runtime diagnostics via `MacFrameworkInfo`.

---

## 1. The 7 Official NuGet Packages

MacUI.Sharp splits its core framework, SkiaSharp rendering API backend, native desktop hosts, single-install desktop bundle, headless UI testing SDK, and `dotnet new` project templates into **7 focused, strictly acyclic NuGet packages** that ship in lockstep under a single version (`1.0.0-beta.1`).

```mermaid
flowchart LR
    Desktop["MacUI.Sharp.Desktop<br/>All-in-One Desktop Bundle (Recommended)"]
    Win32["MacUI.Sharp.Win32<br/>Windows (Win32) Platform Backend"]
    Linux["MacUI.Sharp.Linux<br/>Linux (X11 / Native Wayland) Backend"]
    Headless["MacUI.Sharp.Headless<br/>Headless UI Testing SDK"]
    Skia["MacUI.Sharp.Skia<br/>SkiaSharp Rendering API Backend"]
    Core["MacUI.Sharp<br/>Pure Managed Core (Zero Native Deps)"]
    Templates["MacUI.Sharp.Templates<br/>dotnet new Project Templates"]

    Desktop --> Win32
    Desktop --> Linux
    Desktop --> Skia
    Desktop --> Core
    Win32 --> Skia
    Win32 --> Core
    Linux --> Skia
    Linux --> Core
    Headless --> Skia
    Headless --> Core
    Skia --> Core
    Templates -. "scaffolds projects referencing" .-> Desktop
```

### 1.1 Package Catalog & Selection Guide

| Package | Role | Target Frameworks | Direct Project Dependencies | External Runtime Dependencies | When to Choose & Install Command |
| :--- | :--- | :---: | :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | Desktop bundle (Recommended) | `net48`, `net8.0`–`net11.0` | `MacUI.Sharp`, `MacUI.Sharp.Skia`, `MacUI.Sharp.Win32`, `MacUI.Sharp.Linux` | Transitively flows the 4 packages above | **Default choice for cross-platform desktop apps.** Provides reflection-free `MacDesktopApp.Create()` and `.UseDesktopPlatform()` bootstrapping.<br/>`dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1` |
| **`MacUI.Sharp`** | Pure managed core library | `net48`, `net8.0`–`net11.0` | None | **Zero third-party dependencies** on `.NET 8–11`; `net48` uses compile-time `Microsoft.NETFramework.ReferenceAssemblies.net48` (`PrivateAssets="all"`) | Platform-agnostic control libraries, shared ViewModels, custom theme packs, and domain UI packages.<br/>`dotnet add package MacUI.Sharp --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Skia`** | Rendering API backend | `net48`, `net8.0`–`net11.0` | `MacUI.Sharp` | `SkiaSharp`, `SkiaSharp.HarfBuzz`, and Win32 / Linux native assets (`net48` ships `buildTransitive/net48/MacUI.Sharp.Skia.props`) | SkiaSharp implementation of `IMacCanvas`, `IMacVectorCanvas`, and `IMacCanvasSnapshotProvider`, HarfBuzz/BiDi text shaping, Liquid Glass SkSL edge refraction, and PNG/WebP/JPEG/SVG/PDF export.<br/>`dotnet add package MacUI.Sharp.Skia --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Win32`** | Windows platform host | `net48`, `net8.0`–`net11.0` | `MacUI.Sharp`, `MacUI.Sharp.Skia` | `Avalonia.Angle.Windows.Natives` (`net48` ships `buildTransitive/net48/MacUI.Sharp.Win32.targets`) | Windows-only deployments using `MacApp.Create().UseWin32()`. Includes borderless DWM chrome, Windows 11 Snap Layouts, Per-Monitor V2 DPI, Vista+ COM file dialogs, OLE drag-and-drop, UIA accessibility, and ANGLE/WGL/Vulkan/DIBSection presenters.<br/>`dotnet add package MacUI.Sharp.Win32 --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Linux`** | Linux platform host | `net48`, `net8.0`–`net11.0` | `MacUI.Sharp`, `MacUI.Sharp.Skia` | **Zero managed third-party packages** (dynamic P/Invoke to system `libX11`, `libwayland-client`, `libdbus-1`, `libEGL`, `libGL`) | Linux-only deployments using `MacApp.Create().UseLinux()`. Includes dual X11 and Native Wayland stacks, XDG Desktop Portal, D-Bus SNI tray, AT-SPI2 accessibility, and EGL/GLX/SHM/Software presenters.<br/>`dotnet add package MacUI.Sharp.Linux --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Headless`** | Headless UI testing SDK | `net48`, `net8.0`–`net11.0` | `MacUI.Sharp`, `MacUI.Sharp.Skia` | **Zero windowing or display-server dependencies** (does not pull Win32 or Linux hosts) | Windowless, deterministic UI automation tests and offscreen Skia golden PNG snapshot diffs in Windows and Linux CI (no `Xvfb` required).<br/>`dotnet add package MacUI.Sharp.Headless --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Templates`** | `dotnet new` template pack | Content-only `Template` package (scaffolds `net48` and `net8.0`–`net11.0` apps) | None (`SuppressDependenciesWhenPacking=true`) | None (`IncludeBuildOutput=false`) | Scaffolds starter apps with `dotnet new macui-app` and `dotnet new macui-mvvm` (supports `-f`, `--lang en-US`, and `--aot`).<br/>`dotnet new install MacUI.Sharp.Templates::1.0.0-beta.1` |

### 1.2 Packaging Hygiene, SourceLink & `.NET Framework 4.8` Transitive Assets

All official packages inherit shared release metadata from the repository root `Directory.Build.props`:

- **Deterministic builds & SourceLink**: Every library compiles with `<Deterministic>true</Deterministic>`, `<PublishRepositoryUrl>true</PublishRepositoryUrl>`, `<EmbedUntrackedSources>true</EmbedUntrackedSources>`, Portable PDBs (`<DebugType>portable</DebugType>`), and `.snupkg` symbol packages (`<IncludeSymbols>true</IncludeSymbols>`), allowing debuggers to step straight into exact GitHub source revisions.
- **Unified package assets**: Every `.nupkg` ships with the bilingual `NUGET_README.md`, high-resolution `icon.png`, and MIT `LICENSE`.
- **Automatic `.NET Framework 4.8` native asset management**:
  - `MacUI.Sharp.Skia` ships `build/net48/MacUI.Sharp.Skia.props` and `buildTransitive/net48/MacUI.Sharp.Skia.props`, which strip the ~17 MB of unused `.dylib` binaries (`libSkiaSharp.dylib` / `libHarfBuzzSharp.dylib`) that SkiaSharp/HarfBuzzSharp transitively include on `net48`.
  - `MacUI.Sharp.Win32` ships `build/net48/MacUI.Sharp.Win32.targets` and `buildTransitive/net48/MacUI.Sharp.Win32.targets`, which automatically stage architecture-specific `x64/`, `x86/`, and `arm64/` copies of `av_libglesv2.dll` (ANGLE Direct3D 11) for `dotnet build`, `dotnet publish`, and `dotnet clean` on `net48` AnyCPU projects.
- **Automatic template version stamping**: `MacUI.Sharp.Templates` runs an inline Roslyn MSBuild task (`StampTemplatePackageVersions`) during `dotnet pack` to stamp the active release version (`1.0.0-beta.1`) directly into the `macui-app` and `macui-mvvm` template `.csproj` files so scaffolded apps never drift behind the current release.

---

## 2. Strict 5-TFM & Platform Support Matrix

### 2.1 Official 5-TFM Matrix

All 6 library packages multi-target the exact **5 target frameworks** defined in `<MacUITargetFrameworks>`:

```xml
<MacUITargetFrameworks>net48;net8.0;net9.0;net10.0;net11.0</MacUITargetFrameworks>
```

| Target Framework | Runtime Family | NativeAOT & IL Trimming | Typical Role |
| :--- | :--- | :---: | :--- |
| **`net48`** | .NET Framework 4.8 | Not applicable (Classic CLR) | Modernizing existing Windows enterprise, industrial, and air-gapped `.NET Framework` desktop clients without rewriting the host runtime |
| **`net8.0`** | .NET 8 (LTS) | Full support | Long-term support production desktop deployments on Windows and Linux |
| **`net9.0`** | .NET 9 (STS) | Full support | Modern .NET desktop deployments with updated JIT and NativeAOT optimizations |
| **`net10.0`** | .NET 10 (LTS) | Full support | Recommended default target for new apps and `dotnet new` templates |
| **`net11.0`** | .NET 11 | Full support | Forward-compatible runtime and compiler support for bleeding-edge .NET toolchains |

**Why MacUI.Sharp targets explicit runtime TFMs directly:**

- **Direct `net48` fidelity**: `.NET Framework 4.8` apps resolve native `lib/net48/` assemblies directly—avoiding compatibility-facade overhead and automatically receiving `buildTransitive/net48/` native binary rules. Cross-compilation on Linux CI uses `Microsoft.NETFramework.ReferenceAssemblies.net48` (`PrivateAssets="all"`).
- **Full modern .NET capabilities on `.NET 8–11`**: Targeting `net8.0` through `net11.0` directly enables `IsTrimmable`, `IsAotCompatible`, `[ModuleInitializer]`, `[UnmanagedCallersOnly]`, `[UnsafeAccessor]`, `ComWrappers`, `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()` compile-time constant folding, and `Span<T>` zero-allocation hot paths.
- **Automated enforcement**: The test suite verifies that all 6 shipped library assemblies target only the five explicit TFMs (`net48;net8.0;net9.0;net10.0;net11.0`) with zero legacy compatibility-facade references.

### 2.2 Supported Desktop Platforms (Windows & Linux Only)

MacUI.Sharp focuses **exclusively on Windows and Linux desktops**, channeling all engineering effort into delivering authentic Sequoia and Liquid Glass desktop experiences across Win32, X11, and Native Wayland:

| Operating System | Native Windowing Backend | Rendering API Priority & Self-Healing Fallback | Headless CI (`MacUI.Sharp.Headless`) |
| :--- | :--- | :--- | :---: |
| **Windows**<br/>(Windows 10 / 11; `x64`, `x86`, `ARM64`) | `MacUI.Sharp.Win32`<br/>(Win32 + DWM + Imm32 + Vista+ COM dialogs + OLE drag-and-drop + UIA) | `ANGLE EGL (Direct3D 11)` → `WGL (OpenGL)` → optional `Vulkan` → `GDI DIBSection` zero-copy software fallback | Supported (windowless, zero GPU) |
| **Linux**<br/>(Major distros; `x64`, `ARM64`) | `MacUI.Sharp.Linux`<br/>(**X11** & **Native Wayland** dual stacks + XIM / `zwp_text_input_v3` + XDG Portal + D-Bus SNI tray + AT-SPI2) | **Wayland**: `WaylandEgl` → `WaylandShm` (double-buffered ARGB8888) → `Software`<br/>**X11**: `EGL` → `GLX` → optional `Vulkan` → `XPutImage` zero-copy software fallback | Supported (zero `Xvfb`, zero compositor, zero GPU) |

---

## 3. NativeAOT & IL Trimming (`IsTrimmable`, `IsAotCompatible`, `PublishAot=true`)

On `.NET 8`, `.NET 9`, `.NET 10`, and `.NET 11`, NativeAOT (`PublishAot=true`) and IL trimming (`PublishTrimmed=true`) are first-class engineering requirements validated on every change.

### 3.1 Package-Level AOT & Trimming Contracts

All 6 library projects (`MacUI.Sharp`, `MacUI.Sharp.Skia`, `MacUI.Sharp.Win32`, `MacUI.Sharp.Linux`, `MacUI.Sharp.Desktop`, and `MacUI.Sharp.Headless`) declare trimming and AOT compatibility explicitly for every `.NET 8+` target:

```xml
<IsTrimmable Condition="'$(TargetFramework)' != '' and $([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net8.0'))">true</IsTrimmable>
<IsAotCompatible Condition="'$(TargetFramework)' != '' and $([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net8.0'))">true</IsAotCompatible>
```

### 3.2 Reflection-Free Bootstrapping & Cross-Platform Dead-Code Stripping

When an application references `MacUI.Sharp.Desktop` and launches via `MacDesktopApp.Create()` (or `MacApp.Create().UseDesktopPlatform()`):

1. On `.NET 8–11`, `DesktopPlatformModuleInitializer` runs a `[ModuleInitializer]` that calls `MacDesktopApp.EnsurePlatformRegistered()`.
2. Platform selection branches directly on `OperatingSystem.IsWindows()` and `OperatingSystem.IsLinux()`, delegating to `[MethodImpl(MethodImplOptions.NoInlining)]` registration methods (`RegisterWin32Platform` / `RegisterLinuxPlatform`).
3. Both **ILLink** and the **NativeAOT compiler (ILC)** constant-fold the target OS for your RID:
   - Publishing `-r win-x64` or `-r win-arm64` strips the entire `MacUI.Sharp.Linux` backend.
   - Publishing `-r linux-x64` or `-r linux-arm64` strips the entire `MacUI.Sharp.Win32` backend.

### 3.3 Zero-Reflection Subsystems Across Core & Platform Backends

To keep `PublishAot=true` builds 100% warning-free (`IL2026`, `IL2050`, `IL2075`, `IL3050`), every core subsystem that traditionally leans on runtime reflection or built-in COM marshalling has a dedicated AOT-safe architecture:

#### 1. `MacPropertyGrid.BindTarget<T>` (Typed Descriptors, Zero Reflection)

The convenience method `MacPropertyGrid.BindObject(object?)` inspects POCO properties via reflection and is explicitly annotated with `[RequiresUnreferencedCode(...)]` on `.NET 8+` so trim and AOT analyzers flag it immediately. For NativeAOT and trimmed apps, use **`BindTarget<T>`** with strongly typed **`MacPropertyDescriptor<T>`** delegates (`Getter` / `Setter`) across all `MacPropertyKind` editors (`Text`, `Number`, `Toggle`, `Choice` / `Enum`, `Color`, `Slider`, `ReadOnly`):

```csharp
using MacUI.Sharp.Controls;

public sealed class ShaderSettings
{
    public string PresetName { get; set; } = "Liquid Glass";
    public double BlurRadius { get; set; } = 28.0;
    public bool UseSquircle { get; set; } = true;
    public string Quality { get; set; } = "High";
}

var settings = new ShaderSettings();
var propertyGrid = new MacPropertyGrid();

propertyGrid.BindTarget(
    settings,
    new MacPropertyDescriptor<ShaderSettings>[]
    {
        new(
            key: "preset",
            name: "Preset Name",
            category: "Appearance",
            kind: MacPropertyKind.Text,
            getter: static s => s.PresetName,
            setter: static (s, v) => s.PresetName = v?.ToString() ?? string.Empty,
            description: "Display name for the active surface preset."),
        new(
            key: "blur",
            name: "Blur Radius",
            category: "Appearance",
            kind: MacPropertyKind.Slider,
            getter: static s => s.BlurRadius,
            setter: static (s, v) => s.BlurRadius = Convert.ToDouble(v),
            description: "Backdrop blur sigma in DIPs.",
            min: 0.0,
            max: 64.0,
            step: 1.0),
        new(
            key: "squircle",
            name: "Apple Squircle",
            category: "Geometry",
            kind: MacPropertyKind.Toggle,
            getter: static s => s.UseSquircle,
            setter: static (s, v) => s.UseSquircle = v is bool b && b),
        new(
            key: "quality",
            name: "Quality Tier",
            category: "Rendering",
            kind: MacPropertyKind.Enum,
            getter: static s => s.Quality,
            setter: static (s, v) => s.Quality = v?.ToString() ?? "High",
            options: new[] { "Low", "Medium", "High" })
    });
```

#### 2. `MacDockWorkspace.SaveLayoutJson` & `RestoreLayoutJson`

`MacDockWorkspace` persists and restores docking layouts—including schema `version`, `leftWidth` / `rightWidth` / `bottomHeight`, collapsed zone flags, active tab IDs (`activePanelIds`), and ordered `panels`—without ever invoking reflection-based `JsonSerializer.Serialize<T>`:

- On **`.NET 8–11`**, `SaveLayoutJson()` streams JSON directly through `System.Text.Json.Utf8JsonWriter`, and `RestoreLayoutJson(string)` reads structured tokens via `JsonDocument.Parse(...)` with strict depth and syntax validation.
- On **`.NET Framework 4.8`**, the exact same schema is emitted via a zero-dependency `StringBuilder` writer and parsed by an internal recursive-descent `DockLayoutJsonParser`.

```csharp
using MacUI.Sharp.Controls;

string snapshot = workspace.SaveLayoutJson();
// Persist snapshot to disk, then restore later without throwing on malformed input:
bool applied = workspace.RestoreLayoutJson(snapshot);
```

#### 3. `MacTheme` & `MacThemeOverrides` (`[UnsafeAccessor]` Typography Scaling)

`MacTheme` supports immutable built-in themes (`MacTheme.Light(...)`, `MacTheme.Dark(...)`), custom brand accent themes (`MacTheme.CreateCustom(...)`, `MacTheme.CreateFromHex(...)`), and scoped `MacThemeOverrides` (`CustomAccentColor`, `FontFamily`, `FontScale`, `CornerRadiusScale`, and `CustomTokens`).

- On **`.NET 8–11`**, constructing scaled `MacTypography` instances uses C# 12 / .NET 8 **`[UnsafeAccessor(UnsafeAccessorKind.Constructor)]`** (`ConstructScaledTypography`), achieving zero reflection and zero trim warnings.
- On **`.NET Framework 4.8`**, `#else` falls back transparently to a cached `ConstructorInfo`.

#### 4. `MacDevToolsInspector` (Zero-Reflection In-App `F12` DevTools)

The built-in `F12` developer tools (`MacDevToolsOverlay`, backed by `MacUI.Sharp.Diagnostics.MacDevToolsInspector`) run identically inside JIT, trimmed, and NativeAOT executables:

- **`FormatTypeName(MacElement?)`** resolves control names through a static `KnownTypeNames` dictionary and strips generic arity suffixes without reflection metadata queries.
- **`ExtractProperties(MacElement)`** inspects every control via compile-time C# type pattern matching across five structured categories (`Identity`, `Layout`, `State`, `Accessibility`, and `Control`)—never calling `Type.GetProperties()`.
- **`FlattenVisualTree(...)`** and **`BuildAccessibilityPreview(...)`** traverse the live visual and accessibility trees with cycle-guarded reference comparers.

#### 5. Win32 `ComWrappers` UIA Vtables (and Native Interop)

Built-in `[ComImport]` / `[ComVisible]` runtime COM marshalling is unsupported in NativeAOT. On **`.NET 8–11`**, `MacUI.Sharp.Win32` replaces classic COM interop with **`Win32UiaComWrappers : ComWrappers`** inside `Win32AccessibilityProvider`:

- Constructs `UIAutomationCore.idl`-compliant COM vtables via `ComputeVtables(...)` backed by static **`[UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]`** function pointers.
- Exposes all 3 core UIA fragment interfaces (`IRawElementProviderSimple`, `IRawElementProviderFragment`, `IRawElementProviderFragmentRoot`) and all 12 UIA pattern interfaces (`IInvokeProvider`, `IToggleProvider`, `IValueProvider`, `IRangeValueProvider`, `ISelectionProvider`, `ISelectionItemProvider`, `IExpandCollapseProvider`, `IScrollProvider`, `IGridProvider`, `IGridItemProvider`, `ITextProvider`, `ITextRangeProvider`), including native `VARIANT` and `SAFEARRAY` marshalling through `oleaut32.dll`.
- Preserves classic `[ComImport]` / `[ComVisible(true)]` declarations cleanly under `#if !NET8_0_OR_GREATER` for `.NET Framework 4.8`.

Similarly, Win32 Vista+ file dialogs (`IFileOpenDialog` / `IFileSaveDialog`), taskbar integration (`ITaskbarList3`), and OLE drag-and-drop (`IDropTarget` / `IDropSource` / `IDataObject`) all use manual COM vtables rather than dynamic RCW proxies, while `MacUI.Sharp.Linux` communicates with X11, Native Wayland, D-Bus SNI, and AT-SPI2 exclusively via static P/Invoke and native function pointers.

::: tip Continuous NativeAOT Smoke Gate, `MacNotes` Verification & 500-Cycle Soak Suite
- **AOT smoke harness (`tests/MacUI.Sharp.AotSmoke`)**: Compiled with `<EnableTrimAnalyzer>true</EnableTrimAnalyzer>`, `<EnableAotAnalyzer>true</EnableAotAnalyzer>`, `<EnableSingleFileAnalyzer>true</EnableSingleFileAnalyzer>`, and `PublishAot=true` on Windows and Linux CI runners to exercise Skia/HarfBuzz rendering, Liquid Glass shaders, MVVM binding, `MacPropertyGrid.BindTarget<T>`, `MacDockWorkspace.SaveLayoutJson()`, `MacTheme`, `MacDevToolsInspector`, `MacUI.Sharp.Headless`, Win32 UIA fragments, Linux Wayland protocol descriptors, and AT-SPI2 trees.
- **NativeAOT-verified reference app (`samples/MacNotes`)**: Multi-targets all 5 TFMs with `IsTrimmable=true` and `IsAotCompatible=true` on `.NET 8–11`, launches directly via `dotnet run --project samples/MacNotes/MacNotes.csproj -f net10.0`, and verifies a full 3-pane MVVM Markdown studio (with zero-reflection JSON auto-save, multi-window pop-out, OKLCH theming, and `F12` DevTools) under `PublishAot=true` with zero warnings.
- **500-cycle leak/stress & soak verification suite**: Introduced in `V0.9-RC4` and enforced continuously for `V1.0-BETA`, exercising 500 consecutive stress cycles across `net48;net8.0;net9.0;net10.0;net11.0`—covering repeated window creation/disposal, visual tree churn, Liquid Glass & theme switching, virtualized scrolling, and offscreen Skia rendering—to guarantee deterministic resource cleanup and bounded memory stability heading into `V1.0`.
:::

### 3.4 Publishing NativeAOT & Trimmed Binaries

#### Quick Scaffolding with `--aot`

Use the official `dotnet new` template pack to generate an AOT-ready project immediately:

```bash
dotnet new install MacUI.Sharp.Templates::1.0.0-beta.1
dotnet new macui-app -n MyNativeApp -f net10.0 --lang en-US --aot
```

#### Minimal `.csproj` for NativeAOT

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <PublishAot>true</PublishAot>
    <InvariantGlobalization>false</InvariantGlobalization>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="MacUI.Sharp.Desktop" Version="1.0.0-beta.1" />
  </ItemGroup>
</Project>
```

::: info Globalization & Localized Controls
Keep `<InvariantGlobalization>false</InvariantGlobalization>` if your app formats localized dates, calendars (`MacDateTimePicker`), currencies, or bilingual UI text.
:::

#### Publish Commands (`win-x64` / `linux-x64`)

NativeAOT builds native executables for the host OS (Windows builds `win-x64` / `win-arm64`; Linux builds `linux-x64` / `linux-arm64`):

```bash
# Windows x64 NativeAOT (requires Visual Studio "Desktop development with C++" workload)
dotnet publish -c Release -r win-x64

# Windows ARM64 NativeAOT
dotnet publish -c Release -r win-arm64

# Linux x64 NativeAOT (requires clang and zlib1g-dev / zlib-devel)
dotnet publish -c Release -r linux-x64

# Linux ARM64 NativeAOT
dotnet publish -c Release -r linux-arm64
```

If you prefer a trimmed self-contained JIT deployment without installing a native C/C++ linker toolchain, omit `<PublishAot>true</PublishAot>` and publish with IL trimming instead:

```bash
# Self-contained IL-trimmed Windows x64 build
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishTrimmed=true

# Self-contained IL-trimmed Linux x64 build
dotnet publish -c Release -r linux-x64 --self-contained true -p:PublishTrimmed=true
```

#### Application-Side Checklist for Zero AOT Warnings

1. Use `MacDesktopApp.Create()` (or `.UseDesktopPlatform()`) instead of reflection-based host discovery.
2. Use `MacPropertyGrid.BindTarget<T>` with `MacPropertyDescriptor<T>` instead of `BindObject`.
3. Provide explicit `ValueSelector` / `SummarySelector` lambdas on `MacDataGridColumn` rather than property-name reflection.
4. For your own app's JSON persistence, use `System.Text.Json` source generation (`[JsonSerializable]`) or `Utf8JsonWriter` / `JsonDocument` (as demonstrated in `samples/MacNotes` and `MacDockWorkspace.SaveLayoutJson()`).

---

## 4. Public API Stability, Validation & Runtime Diagnostics

### 4.1 SemVer 2.0 Public API Stability Contract (`V0.9` → `V1.0-BETA` → `V1.0`)

MacUI.Sharp follows **[Semantic Versioning 2.0.0](https://semver.org/)** with a clearly defined stabilization path into `1.0`:

| Release Stage | Example Version | Public API Policy | Permitted Changes |
| :--- | :---: | :--- | :--- |
| **`V0.9` (Completed)** | `0.9.0-rc.1`–`0.9.0-rc.4` | **Pre-1.0 stabilization & soak verification** | Package validation enabled, XML docs audited, low-level interop hidden, `MacFluentExtensions` & `MacFrameworkInfo` finalized, NativeAOT-verified `samples/MacNotes` studio, 500-cycle leak/stress & soak verification suite, and full bilingual docs validated |
| **`V1.0-BETA` (Current)** | `1.0.0-beta.1` | **Public API freeze & verification** | All public types, methods, properties, and event signatures across the 6 library packages are frozen; only bug fixes, platform patches, performance improvements, docs, and strictly additive APIs are accepted |
| **`V1.0` & `1.x` Series** | `1.0.0`, `1.1.0`, `1.1.1` | **Strict SemVer 2.0.0 compatibility** | Full binary and source backward compatibility across every `1.x` update |

#### SemVer Rules Starting at `1.0.0`

- **PATCH (`1.x.y` → `1.x.(y+1)`)**: Backward-compatible bug fixes, OS/compositor compatibility updates, security fixes, and performance improvements with zero public API signature changes (100% drop-in binary compatible).
- **MINOR (`1.x.y` → `1.(x+1).0`)**: Backward-compatible additions only—new controls, new `MacFluentExtensions` builders, new optional capability interfaces (`I*Capability`), or new method overloads (never adding optional parameters to an existing compiled method signature in a way that breaks binary callers). Any API scheduled for retirement is marked `[Obsolete("...")]` with a clear replacement and remains callable for the entire `1.x` major lifecycle.
- **MAJOR (`2.0.0`)**: Only a major version bump may remove previously `[Obsolete]` APIs or introduce breaking signature changes.

#### Stability Contract Boundary

- **Covered by the stability guarantee**: Every `public` type and member in official `MacUI.Sharp.*` namespaces (`MacUI.Sharp.Abstractions`, `MacUI.Sharp.Animation`, `MacUI.Sharp.Binding`, `MacUI.Sharp.Controls`, `MacUI.Sharp.Core`, `MacUI.Sharp.Data`, `MacUI.Sharp.Desktop`, `MacUI.Sharp.Diagnostics`, `MacUI.Sharp.Facades`, `MacUI.Sharp.Graphics`, `MacUI.Sharp.Headless`, `MacUI.Sharp.Input`, `MacUI.Sharp.Layout`, `MacUI.Sharp.Localization`, `MacUI.Sharp.Overlay`, `MacUI.Sharp.Primitives`, `MacUI.Sharp.Skia`, `MacUI.Sharp.Text`, `MacUI.Sharp.Theme`, etc.) that is **not** marked `[EditorBrowsable(EditorBrowsableState.Never)]`.
- **Excluded from the stability guarantee**:
  - Low-level native P/Invoke structs/methods and cross-TFM polyfill helpers annotated with `[EditorBrowsable(EditorBrowsableState.Never)]`;
  - `internal` types and members shared strictly among first-party assemblies via `[InternalsVisibleTo]`.

### 4.2 `<EnablePackageValidation>true</EnablePackageValidation>` & `[InternalsVisibleTo]`

Every one of the 6 core library `.csproj` files enables the .NET SDK's built-in package validation gate:

```xml
<PropertyGroup>
  <EnablePackageValidation>true</EnablePackageValidation>
</PropertyGroup>
```

During `dotnet pack`, MSBuild automatically enforces:

1. **Cross-TFM surface parity**: Compares the public API exported by `net48`, `net8.0`, `net9.0`, `net10.0`, and `net11.0` within each `.nupkg` so no TFM silently drops a public type, property, or overload.
2. **Compile/runtime asset integrity**: Validates that every `lib/<tfm>/` reference and runtime assembly matches its declared package contract.
3. **Baseline binary compatibility**: Once `1.0.0` ships, enabling `PackageValidationBaselineVersion` runs `Microsoft.DotNet.ApiCompat` automatically against the previous stable `.nupkg` (catching `CP0001`–`CP0020` binary-breaking changes at pack time).

To avoid exposing internal plumbing just to wire sibling packages together:

- `MacUI.Sharp` grants `[InternalsVisibleTo]` strictly to its 5 sibling first-party libraries (`MacUI.Sharp.Skia`, `MacUI.Sharp.Win32`, `MacUI.Sharp.Linux`, `MacUI.Sharp.Desktop`, `MacUI.Sharp.Headless`) and `MacUI.Sharp.Tests`.
- Sibling library assemblies expose internals only to `MacUI.Sharp.Tests` (plus `MacUI.Sharp.AotSmoke` for `MacUI.Sharp.Win32` and `MacUI.Sharp.Linux` protocol smoke checks).
- An automated **6-assembly Public API Hygiene test suite** (`V09RC2PublicApiAndFluentExtensionsTests`) runs across all 5 TFMs to verify strict `MacUI.Sharp.*` namespace confinement, explicit 5-TFM purity with zero compatibility-facade references, strict Windows/Linux desktop platform boundaries, `[EditorBrowsable(Never)]` enforcement, `[InternalsVisibleTo]` wiring, and valid XML documentation output for every assembly.
- The **500-cycle leak/stress & soak verification suite** (`V09RC4LeakAndStressSoakTests`, introduced in `V0.9-RC4`) complements API hygiene across all 5 TFMs, ensuring repeated window lifecycles, theme/style transitions, control allocations, and offscreen Skia snapshots remain leak-free and deterministic.

### 4.3 `[EditorBrowsable(Never)]` Interop & Polyfill Hiding

Because MacUI.Sharp ships zero-dependency Win32, X11, and Wayland native interop alongside `.NET Framework 4.8` compatibility helpers, low-level infrastructure types—such as `Win32Native`, `X11Native`, `WaylandNative`, `MathHelper`, and their raw interop structs and delegates—are decorated with:

```csharp
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
```

- **Clean IDE completion**: Visual Studio, JetBrains Rider, and VS Code (C# Dev Kit) automatically filter these raw P/Invoke symbols out of IntelliSense lists in consuming NuGet projects.
- **Recommended usage**: Application code should target the stable high-level abstractions (`MacDesktopApp`, `MacApp`, `MacConfig`, `MacWindowManager`, `MacScreen`, `IRichClipboard`, `MacDragDrop`, `MacFileDialog`, and `I*Capability` interfaces) rather than calling `[EditorBrowsable(Never)]` native declarations directly.

### 4.4 Shipped XML Documentation

`Directory.Build.props` enables `<GenerateDocumentationFile>true</GenerateDocumentationFile>` globally. Consequently, all 6 library NuGet packages ship matching `MacUI.Sharp*.xml` IntelliSense documentation files inside every target directory (`lib/net48/`, `lib/net8.0/`, `lib/net9.0/`, `lib/net10.0/`, and `lib/net11.0/`). (`MacUI.Sharp.Templates` is a content-only template package with no compiled assembly.)

All 7 official packages undergo XML documentation audits to ensure every core public API carries clear summary/parameter docs and valid `<see cref="..."/>` links with zero documentation warnings.

### 4.5 Reflection-Free Runtime Metadata: `MacFrameworkInfo`

To make startup logs, crash reports, DevTools status bars, and About dialogs effortless in both JIT and NativeAOT builds, `MacUI.Sharp.Diagnostics.MacFrameworkInfo` provides static, trimming- and NativeAOT-safe framework metadata:

| Member | Type | Description / Example Value |
| :--- | :--- | :--- |
| `Name` | `const string` | Canonical framework name (`"MacUI.Sharp"`) |
| `Version` | `string` | Normalized semantic version of `MacUI.Sharp` with any `+commitSha` metadata suffix stripped (e.g., `"1.0.0-beta.1"`) |
| `ProjectUrl` | `const string` | Official documentation site URL (`"https://xiaobai-lethe.github.io/MacUI.Sharp/"`) |
| `RepositoryUrl` | `const string` | Official GitHub repository URL (`"https://github.com/xiaobai-Lethe/MacUI.Sharp"`) |
| `SupportedTargetFrameworks` | `IReadOnlyList<string>` | `["net48", "net8.0", "net9.0", "net10.0", "net11.0"]` |
| `SupportedPlatforms` | `IReadOnlyList<string>` | `["Windows (Win32)", "Linux (X11 / Wayland)"]` |
| `OfficialPackages` | `IReadOnlyList<string>` | Ordered list of all 7 official NuGet package IDs |
| `DefaultVisualStyleSummary` | `string` | `"Liquid Glass / Classic Sequoia"` |
| `RenderingApiSummary` | `string` | `"SkiaSharp (ANGLE D3D11 / WGL / EGL / GLX / Software)"` |
| `FormatDiagnosticBanner()` | `string` | Formats a single-line runtime summary combining name, version, active OS backend, .NET runtime description, visual style, and rendering API summary |

```csharp
using System;
using MacUI.Sharp.Diagnostics;

// 1. Emit a standardized single-line startup banner to logs or console:
// Example output:
// MacUI.Sharp 1.0.0-beta.1 | Windows (Win32) | .NET 10.0.0 | Liquid Glass / Classic Sequoia | SkiaSharp (ANGLE D3D11 / WGL / EGL / GLX / Software)
Console.WriteLine(MacFrameworkInfo.FormatDiagnosticBanner());

// 2. Populate an About dialog or crash report without reflection:
string frameworkVersion = MacFrameworkInfo.Version;
string targetMatrix = string.Join(", ", MacFrameworkInfo.SupportedTargetFrameworks);
string officialPackages = string.Join(", ", MacFrameworkInfo.OfficialPackages);
```

---

## Further Reading

- [Getting Started](/en/usage/getting-started)
- [130+ Controls Guide](/en/usage/controls-guide)
- [Theming & Liquid Glass](/en/usage/theming-and-liquid-glass)
- [Headless Testing & DevTools](/en/usage/headless-and-devtools)
- [Platforms & Accessibility](/en/development/platforms-and-accessibility)
- [FAQ & Troubleshooting](/en/help/faq-and-troubleshooting)
