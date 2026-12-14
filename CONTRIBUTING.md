# Contributing to MacUI.Sharp / 贡献指南

Thank you for your interest in contributing to **MacUI.Sharp**! Whether you are fixing a rendering API issue, adding a macOS-style control, improving Win32 / Linux (X11 & native Wayland) integration, or refining the documentation, contributions of all sizes are welcome.

感谢您关注并参与 **MacUI.Sharp**！无论是修复渲染API 细节、新增 macOS 风格控件、完善 Win32 / Linux（X11 与原生 Wayland）平台体验，还是改进文档与示例，都非常欢迎提交 PR 或 Issue。

---

## Table of Contents / 目录

1. [Development Environment Setup / 开发环境准备](#1-development-environment-setup--开发环境准备)
2. [Repository Structure / 仓库结构](#2-repository-structure--仓库结构)
3. [Coding Standards and net48 Compatibility / 编码规范与 net48 兼容](#3-coding-standards-and-net48-compatibility--编码规范与-net48-兼容)
4. [UI Control and Localization Conventions / 控件视觉与多语言约定](#4-ui-control-and-localization-conventions--控件视觉与多语言约定)
5. [Building, Testing, and NativeAOT Verification / 编译、单元测试与 NativeAOT 验证](#5-building-testing-and-nativeaot-verification--编译单元测试与-nativeaot-验证)
6. [Visual Screenshot Verification / 本地界面截图验证](#6-visual-screenshot-verification--本地界面截图验证)
7. [Local Documentation Preview / 本地预览文档站](#7-local-documentation-preview--本地预览文档站)
8. [Pull Request Workflow / PR 提交流程](#8-pull-request-workflow--pr-提交流程)

---

## 1. Development Environment Setup / 开发环境准备

### .NET SDKs (Required / 必装)

MacUI.Sharp supports **.NET Framework 4.8** and **.NET 8–11**:

```text
net48;net8.0;net9.0;net10.0;net11.0
```

- Install **.NET 8.0, 9.0, 10.0, and 11.0 SDKs** so all modern target frameworks can be built and tested locally.
- `.NET Framework 4.8` (`net48`) builds automatically on **both Windows and Linux** via `Microsoft.NETFramework.ReferenceAssemblies.net48` (already configured in `Directory.Build.props`). Running `net48` binaries and tests requires Windows.

### Node.js (Optional, for Docs / 可选，用于编辑文档)

- Install **Node.js 22 LTS** or newer if you are working on files under `docs/`.

---

## 2. Repository Structure / 仓库结构

| Path | Description / 说明 | NuGet Package |
| :--- | :--- | :--- |
| `src/MacUI.Sharp.Desktop` | Single-install desktop bundle (`MacDesktopApp.Create()` / `UseDesktopPlatform()`) aggregating Core, Skia 渲染API, Win32, and Linux with zero-reflection NativeAOT platform registration | `MacUI.Sharp.Desktop` |
| `src/MacUI.Sharp` | Core UI tree, layout engine, theming & accent colors, spring animations, MVVM binding (`MacBindingScope` / `ICommand` / `MacForm`), drag-drop, rich clipboard, localization, 125 macOS-style controls, and 342 built-in vector icons (`MacIconCatalog`) | `MacUI.Sharp` |
| `src/MacUI.Sharp.Skia` | Skia 渲染API (`SkiaMacCanvas`, `SkiaSurfaceHost` retained GPU offscreen layer), HarfBuzz shaping, continuous rounded-rect (squircle) paths, Liquid Glass blur, path/noise/typeface/image caches, `SkiaTextMeasurer`, Genie mesh renderer, PNG snapshot exporter | `MacUI.Sharp.Skia` |
| `src/MacUI.Sharp.Win32` | Native Win32 window host, Per-Monitor V2 HiDPI, multi-monitor maximize & `Win32OsPopupWindow`, ANGLE EGL (D3D11) / WGL / Vulkan probe / GDI fallback, AOT-friendly OLE drag-drop, `IMM32` IME, `Win32TrayIcon`, `Win32GenieAnimator` | `MacUI.Sharp.Win32` |
| `src/MacUI.Sharp.Linux` | Native Linux X11 & native Wayland (`xdg_toplevel` / `wl_egl_window` / `wl_shm`) window host, EGL / GLX / Vulkan probe / `XPutImage` fallback, XDG Desktop Portal dialogs, live Xdnd drag-drop, `X11OsPopupWindow`, `XIM` IME, `LinuxTrayIcon`, `X11GenieAnimator` | `MacUI.Sharp.Linux` |
| `templates/MacUI.Sharp.Templates` | Official `dotnet new` project templates (`macui-app` / `macui-mvvm`) preconfigured with `MacUI.Sharp.Desktop` and `MacDesktopApp.Create()` | `MacUI.Sharp.Templates` |
| `samples/MacUI.Sharp.Demo` | 14-page bilingual Demo (`WinExe` on Windows) covering all 125 controls, `--lang` / `--wayland` / `--genie` modes, and headless CLI screenshot exporter | *(Sample App)* |
| `samples/MacUI.Sharp.Demo.Package` | Per-.NET-version Demo packaging project for GitHub Packages (`net48`, `net8.0`–`net11.0`) | *(Packaging)* |
| `tests/MacUI.Sharp.Tests` | Full 5-TFM (`net48;net8.0;net9.0;net10.0;net11.0`) xUnit v3 test suite on Microsoft.Testing.Platform | *(Test Project)* |
| `tests/MacUI.Sharp.AotSmoke` | Real `PublishAot=true` & `PublishTrimmed=true` native publishing smoke verifier (`net10.0`) exercising `MacDesktopApp`, controls, MVVM, and Skia 渲染API | *(AOT / Trim Smoke)* |
| `docs/` | VitePress documentation site deployed to [GitHub Pages](https://xiaobai-lethe.github.io/MacUI.Sharp/) | *(Docs Site)* |

---

## 3. Coding Standards and net48 Compatibility / 编码规范与 net48 兼容

### 3.1 Target Frameworks / 目标框架约定

- Keep `<MacUITargetFrameworks>net48;net8.0;net9.0;net10.0;net11.0</MacUITargetFrameworks>` in `Directory.Build.props` unchanged.
- Please do not add `netstandard2.0` or drop any of the supported target frameworks (`.NET Framework 4.8` and `.NET 8–11`).

### 3.2 `.NET Framework 4.8` API Compatibility / `.NET Framework 4.8` API 兼容注意

Shared library code should compile cleanly across both `net48` and `net8.0`–`net11.0` without unnecessary `#if` blocks:

| Avoid on `net48` / `net48` 不可用 | Use Instead / 推荐写法 |
| :--- | :--- |
| `Math.Clamp(...)` / `Math.Cbrt(...)` | `MacUI.Sharp.Compatibility.MathHelper.Clamp(...)` / `MathHelper` |
| `OperatingSystem.IsWindows()` / `IsLinux()` | `PlatformInfo.IsWindows` / `PlatformInfo.IsLinux` |
| `Range` / `Index` slicing (`str[^1]`, `arr[1..^1]`) | `str[str.Length - 1]` / `Substring(...)` / explicit loops |
| `string.Contains(string, StringComparison)` | `str.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0` |
| `string.Replace(string, string, StringComparison)` | Custom helper or `IndexOf` / `Substring` |
| `dict.GetValueOrDefault(key)` | `dict.TryGetValue(key, out var val) ? val : fallback` |
| `DateOnly`, `TimeOnly`, `HashCode` | `DateTime`, `TimeSpan`, standard unchecked prime hash |
| C# 8 Default Interface Methods (DIMs) | Explicit abstract members or extension methods |

> [!TIP]
> File-scoped namespaces, `record`, `init`, target-typed `new()`, and nullable reference types **are** supported on `net48` via `src/MacUI.Sharp/Compatibility/CompilerPolyfills.cs`.

### 3.3 Zero Warnings, NativeAOT / Trimming, and Formatting / 编译零警告、NativeAOT / 裁剪与代码格式

- All PRs must build with **zero warnings and zero errors** across all 5 target frameworks (`net48;net8.0;net9.0;net10.0;net11.0`) under `-p:TreatWarningsAsErrors=true`.
- Library code targeting `.NET 8`–`.NET 11` has `IsTrimmable=true` and `IsAotCompatible=true` enabled — avoid reflection/trimming/AOT warnings (`IL2026`, `IL2050`, `IL2075`, `IL3000`, `IL3050`, `CA2255`), wrap modern-only BCL APIs in `#if NET8_0_OR_GREATER`, and use `MacDesktopApp.Create()` with `[STAThread]` for reflection-free app startup.
- Follow `.editorconfig`: UTF-8, LF line endings, 4 spaces for C# (`*.cs`), 2 spaces for XML / `.csproj` / `.props` / JSON / YAML.
- In Chinese comments, docs, and UI text, always use the standard terminology **`渲染API`**.

---

## 4. UI Control and Localization Conventions / 控件视觉与多语言约定

When adding or updating controls under `src/MacUI.Sharp/Controls/`:

1. **Continuous Rounded Corners (Squircle)**: Pass `squircle: true` on rounded rectangles for cards, buttons, popovers, inputs, and window surfaces.
2. **Classic Sequoia & Liquid Glass + Light/Dark Themes**: Support both **Classic (macOS Sequoia)** and **Liquid Glass (macOS 26)** styles via `EffectiveTheme.VisualStyle`, along with **Light & Dark** appearance modes and dynamic accent colors.
3. **Built-in Localization (`MacLocalization.Current`)**: Avoid hardcoding English-only strings (such as `"OK"`, `"Cancel"`, `"Search"`, `"Clear"`, `"Today"`). Read built-in labels from `MacLocalization.Current` and add matching `zh-CN` / `en-US` entries when introducing new text.
4. **Interaction, IME & On-Demand Rendering**: Support hover/press/focus states, keyboard navigation (Tab/Arrows/Enter/Escape), clipboard shortcuts, IME composition where applicable, and call `InvalidateVisual()` only on state changes so idle windows keep CPU usage near 0%.

---

## 5. Building, Testing, and NativeAOT Verification / 编译、单元测试与 NativeAOT 验证

### Windows (All 5 TFMs: `net48`, `net8.0`, `net9.0`, `net10.0`, `net11.0`)

```powershell
# 1. Release build with zero warnings across all 5 target frameworks
dotnet build MacUI.Sharp.sln -c Release -p:TreatWarningsAsErrors=true

# 2. Run the full 5-TFM xUnit v3 test suite (net48, net8.0, net9.0, net10.0, and net11.0)
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj -c Release --no-build
```

### Linux (Build all 5 TFMs + run tests on `net8.0`–`net11.0`)

```bash
# 1. Release build with zero warnings (compiles net48 too via reference assemblies)
dotnet build MacUI.Sharp.sln -c Release -p:TreatWarningsAsErrors=true

# 2. Run xUnit v3 tests on all Linux-supported target frameworks
for tfm in net8.0 net9.0 net10.0 net11.0; do
  dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj -c Release --no-build --framework "$tfm"
done
```

### NativeAOT & Trimming Smoke Verification / 真实 NativeAOT 与裁剪冒烟验证

`tests/MacUI.Sharp.AotSmoke` verifies reflection-free `MacDesktopApp` registration, MVVM bindings, controls, and headless Skia 渲染API rendering in real published binaries:

```powershell
# Windows: Trimmed self-contained smoke check
dotnet publish tests/MacUI.Sharp.AotSmoke/MacUI.Sharp.AotSmoke.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=true -p:TreatWarningsAsErrors=true -o ./artifacts/trim-smoke-win
.\artifacts\trim-smoke-win\MacUI.Sharp.AotSmoke.exe --smoke-verify

# Windows: Real NativeAOT smoke check (requires Visual Studio C++ Desktop Development tools)
dotnet publish tests/MacUI.Sharp.AotSmoke/MacUI.Sharp.AotSmoke.csproj -c Release -r win-x64 -p:PublishAot=true -p:TreatWarningsAsErrors=true -o ./artifacts/aot-smoke-win
.\artifacts\aot-smoke-win\MacUI.Sharp.AotSmoke.exe --smoke-verify
```

```bash
# Linux: Trimmed self-contained smoke check
dotnet publish tests/MacUI.Sharp.AotSmoke/MacUI.Sharp.AotSmoke.csproj -c Release -r linux-x64 --self-contained true -p:PublishTrimmed=true -p:TreatWarningsAsErrors=true -o ./artifacts/trim-smoke-linux
./artifacts/trim-smoke-linux/MacUI.Sharp.AotSmoke --smoke-verify

# Linux: Real NativeAOT smoke check (requires clang and zlib1g-dev)
dotnet publish tests/MacUI.Sharp.AotSmoke/MacUI.Sharp.AotSmoke.csproj -c Release -r linux-x64 -p:PublishAot=true -p:TreatWarningsAsErrors=true -o ./artifacts/aot-smoke-linux
./artifacts/aot-smoke-linux/MacUI.Sharp.AotSmoke --smoke-verify
```

### Local NuGet Pack Check (All 6 Packages) / 本地 6 包打包检查

```powershell
dotnet pack src/MacUI.Sharp/MacUI.Sharp.csproj -c Release --no-build -p:TreatWarningsAsErrors=true -o ./nupkgs
dotnet pack src/MacUI.Sharp.Skia/MacUI.Sharp.Skia.csproj -c Release --no-build -p:TreatWarningsAsErrors=true -o ./nupkgs
dotnet pack src/MacUI.Sharp.Win32/MacUI.Sharp.Win32.csproj -c Release --no-build -p:TreatWarningsAsErrors=true -o ./nupkgs
dotnet pack src/MacUI.Sharp.Linux/MacUI.Sharp.Linux.csproj -c Release --no-build -p:TreatWarningsAsErrors=true -o ./nupkgs
dotnet pack src/MacUI.Sharp.Desktop/MacUI.Sharp.Desktop.csproj -c Release --no-build -p:TreatWarningsAsErrors=true -o ./nupkgs
dotnet pack templates/MacUI.Sharp.Templates/MacUI.Sharp.Templates.csproj -c Release -p:TreatWarningsAsErrors=true -o ./nupkgs
```

---

## 6. Visual Screenshot Verification / 本地界面截图验证

`MacUI.Sharp.Demo` includes a headless CLI screenshot mode (2x HiDPI PNG) so you can quickly inspect control layout, CJK typography, Liquid Glass blur, Dark Mode contrast, and the experimental Genie transition without manual screen capture:

```powershell
# Export a single page (e.g. Liquid Glass Dark, Simplified Chinese)
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- `
  --screenshot ./qa/overview-glass-dark.png `
  --page overview --style glass --theme dark --accent blue --lang zh

# Export a single page in Classic Sequoia Light (English)
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- `
  --screenshot ./qa/buttons-classic-light.png `
  --page buttons --style classic --theme light --lang en

# Batch export all 14 showcase pages (2560x1640 px)
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- `
  --screenshot-all ./qa/all-pages --style glass --theme light --lang zh

# Export the experimental Genie Effect demo frame (p = 0.45)
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- `
  --screenshot-genie ./qa/genie-effect.png --style glass --theme light --lang zh

# Launch the interactive Demo with the experimental Genie Effect enabled
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- --genie

# Launch the interactive Demo on Linux with the native Wayland backend explicitly preferred
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- --wayland
```

Available `--page` IDs: `overview`, `prostudio`, `buttons`, `inputs`, `menus`, `selectors`, `pickers`, `feedback`, `navigation`, `datagrid`, `charts`, `workspace`, `layouts`, `glass`.

---

## 7. Local Documentation Preview / 本地预览文档站

```bash
npm install
npm run docs:dev      # Start live-reloading local docs server
npm run docs:build    # Enforce VitePress dead-link checks & build production static site
```

---

## 8. Pull Request Workflow / PR 提交流程

1. Fork the repository and create a branch from `main` (e.g. `feat/mac-breadcrumb-ellipsis` or `fix/win32-ime-candidate-pos`).
2. Keep commits focused; we recommend Conventional Commit prefixes (`feat:`, `fix:`, `perf:`, `docs:`, `test:`, `refactor:`, `chore:`).
3. Add or update unit tests in `tests/MacUI.Sharp.Tests` for behavior changes or bug fixes.
4. Fill in `.github/PULL_REQUEST_TEMPLATE.md` and attach screenshots when changing visual rendering or controls.
5. Be respectful and constructive in reviews and discussions — please follow our [Code of Conduct](CODE_OF_CONDUCT.md).
