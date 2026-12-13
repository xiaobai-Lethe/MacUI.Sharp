# Contributing to MacUI.Sharp / 贡献指南

Thank you for your interest in contributing to **MacUI.Sharp**! Whether you are fixing a rendering edge case, implementing a new macOS HIG control, improving Win32/X11 platform fidelity, or refining the bilingual VitePress Wiki, your contributions are warmly welcomed.

感谢您关注并参与 **MacUI.Sharp** 开源项目！无论是修复渲染细节、新增 macOS 风格控件、完善 Win32/Linux X11 平台集成，还是改进双语在线文档，我们都非常欢迎您的贡献。

---

## Table of Contents / 目录

1. [Development Environment Setup / 开发环境准备](#1-development-environment-setup--开发环境准备)
2. [Repository Architecture / 仓库结构](#2-repository-architecture--仓库结构)
3. [Mandatory Coding Standards & `.NET Framework 4.8` Compatibility / 强制编码规范与 net48 兼容要求](#3-mandatory-coding-standards--net-framework-48-compatibility--强制编码规范与-net48-兼容要求)
4. [macOS Visual Fidelity & Localization Conventions / macOS 视觉规范与本地化约定](#4-macos-visual-fidelity--localization-conventions--macos-视觉规范与本地化约定)
5. [Building & Running Tests / 编译与单元测试](#5-building--running-tests--编译与单元测试)
6. [Local 2x Retina Visual QA / 本地 2x Retina 视觉回归截图](#6-local-2x-retina-visual-qa--本地-2x-retina-视觉回归截图)
7. [Documentation Preview (VitePress) / 本地预览在线文档](#7-documentation-preview-vitepress--本地预览在线文档)
8. [Pull Request Workflow / PR 提交规范](#8-pull-request-workflow--pr-提交规范)

---

## 1. Development Environment Setup / 开发环境准备

### .NET SDKs (Required / 必装)

MacUI.Sharp strictly targets **5 Target Frameworks**:

```text
net48;net8.0;net9.0;net10.0;net11.0
```

- Install **.NET 8.0, 9.0, 10.0, and 11.0 SDKs** so you can compile and test all modern TFMs locally.
- `.NET Framework 4.8` (`net48`) compiles cleanly on **both Windows and Linux** automatically via `Microsoft.NETFramework.ReferenceAssemblies.net48` (configured in `Directory.Build.props`). Executing `net48` binaries and tests requires Windows.

### Node.js (Optional, for Docs / 可选，用于文档开发)

- Install **Node.js 22 LTS** or newer if you edit files under `docs/`.

---

## 2. Repository Architecture / 仓库结构

| Path | Description / 说明 | NuGet Package |
| :--- | :--- | :--- |
| `src/MacUI.Sharp` | Core UI tree, layout engine, OKLCH theming, RK4 spring physics, data binding, localization, and all 125 macOS controls | `MacUI.Sharp` |
| `src/MacUI.Sharp.Skia` | `SkiaMacCanvas`, Apple G2 Squircle path builder, Liquid Glass backdrop blur, LRU caches, `SkiaTextMeasurer`, Genie mesh renderer, PNG snapshot exporter | `MacUI.Sharp.Skia` |
| `src/MacUI.Sharp.Win32` | Native Win32 window host, Per-Monitor V2 HiDPI, ANGLE EGL (D3D11) / WGL / Vulkan probe / GDI fallback, `IMM32` IME, `Win32TrayIcon`, `Win32GenieAnimator` | `MacUI.Sharp.Win32` |
| `src/MacUI.Sharp.Linux` | Native Linux X11 window host, EGL / GLX / Vulkan probe / `XPutImage` fallback, `XIM` IME, `LinuxTrayIcon`, `X11GenieAnimator` | `MacUI.Sharp.Linux` |
| `samples/MacUI.Sharp.Demo` | 14-page bilingual panoramic showcase Studio Demo + headless 2x Retina PNG exporter | *(Sample App)* |
| `tests/MacUI.Sharp.Tests` | xUnit v3 test suite on Microsoft.Testing.Platform (413 tests × 5 TFMs = 2,065 executions) | *(Test Project)* |
| `docs/` | Official VitePress online Wiki deployed to [GitHub Pages](https://xiaobai-Lethe.github.io/MacUI.Sharp/) | *(Docs Site)* |

---

## 3. Mandatory Coding Standards & `.NET Framework 4.8` Compatibility / 强制编码规范与 net48 兼容要求

### 3.1 Target Framework Policy / 目标框架红线

- **STRICTLY** keep `<MacUITargetFrameworks>net48;net8.0;net9.0;net10.0;net11.0</MacUITargetFrameworks>` unchanged in `Directory.Build.props`.
- **NEVER** add `netstandard2.0` or drop any of the 5 supported TFMs.

### 3.2 `.NET Framework 4.8` API Compatibility Rules / `.NET Framework 4.8` 兼容红线

All library code must compile identically across `net48` and `net8.0`–`net11.0` without conditional-compilation clutter:

| ❌ Forbidden in Shared Code (Breaks `net48`) | ✅ Required MacUI.Sharp Replacement |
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

### 3.3 Zero Compiler Warnings & Formatting / 零警告与代码格式

- All PRs must build with **0 warnings and 0 errors** across all 5 TFMs under `-p:TreatWarningsAsErrors=true`.
- Follow `.editorconfig`: UTF-8, LF line endings, 4 spaces for C# (`*.cs`), 2 spaces for XML / `.csproj` / `.props` / JSON / YAML.

---

## 4. macOS Visual Fidelity & Localization Conventions / macOS 视觉规范与本地化约定

When creating or updating any UI control under `src/MacUI.Sharp/Controls/`:

1. **Apple Continuous-Curvature Squircles**: Use `squircle: true` on rounded rects for cards, buttons, popovers, inputs, and window frames.
2. **Dual Visual Generation (`EffectiveTheme`)**: Support both **Classic (macOS Sequoia)** and **Liquid Glass (macOS 26 Tahoe)** rendering paths via `EffectiveTheme.VisualStyle`, plus **Light & Dark** appearance modes and dynamic **OKLCH accent colors**.
3. **Bilingual Localization (`MacLocalization.Current`)**: Never hardcode English-only user-facing strings (such as `"OK"`, `"Cancel"`, `"Search"`, `"Clear"`, `"Today"`, etc.). Always read from `MacLocalization.Current` and add matching `zh-CN` / `en-US` entries when introducing new built-in UI text.
4. **Full Interactivity & Accessibility**: Support hover/press/focus states, keyboard navigation (Tab/Arrows/Enter/Escape), clipboard shortcuts, IME composition where applicable, and on-demand invalidation (`InvalidateVisual()`) so idle apps consume ~0% CPU.

---

## 5. Building & Running Tests / 编译与单元测试

### Windows (Full 5-TFM Build & Test — 2,065 executions)

```powershell
# 1. Strict Release build across all 5 TFMs with warnings treated as errors
dotnet build MacUI.Sharp.sln -c Release -p:TreatWarningsAsErrors=true

# 2. Run xUnit v3 tests on Microsoft.Testing.Platform across net48, net8.0, net9.0, net10.0, net11.0
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj -c Release --no-build
```

### Linux (Full 5-TFM Build + `net8.0`–`net11.0` Test Suite)

```bash
# 1. Strict Release build (compiles all 5 TFMs including net48 via reference assemblies)
dotnet build MacUI.Sharp.sln -c Release -p:TreatWarningsAsErrors=true

# 2. Execute tests on all Linux-runnable TFMs
for tfm in net8.0 net9.0 net10.0 net11.0; do
  dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj -c Release --no-build --framework "$tfm"
done
```

### Local NuGet Package Verification

```powershell
dotnet pack src/MacUI.Sharp/MacUI.Sharp.csproj -c Release --no-build -o ./nupkgs
dotnet pack src/MacUI.Sharp.Skia/MacUI.Sharp.Skia.csproj -c Release --no-build -o ./nupkgs
dotnet pack src/MacUI.Sharp.Win32/MacUI.Sharp.Win32.csproj -c Release --no-build -o ./nupkgs
dotnet pack src/MacUI.Sharp.Linux/MacUI.Sharp.Linux.csproj -c Release --no-build -o ./nupkgs
```

---

## 6. Local 2x Retina Visual QA / 本地 2x Retina 视觉回归截图

`MacUI.Sharp.Demo` ships with a headless **2x Retina Skia snapshot exporter** so you can visually verify control geometry, CJK typography, Liquid Glass refraction, Dark Mode contrast, and Genie Effect transitions without manually cropping screenshots:

```powershell
# Export a single 2x Retina page (e.g. Liquid Glass Dark, Simplified Chinese)
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- `
  --screenshot ./qa/overview-glass-dark.png `
  --page overview --style glass --theme dark --accent blue --lang zh

# Export a single page in Classic Sequoia Light (English)
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- `
  --screenshot ./qa/buttons-classic-light.png `
  --page buttons --style classic --theme light --lang en

# Batch export all 14 showcase pages at 2x Retina DPI (2560x1640 px)
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- `
  --screenshot-all ./qa/all-pages --style glass --theme light --lang zh

# Export the Experimental macOS Genie Effect visual demonstration (p = 0.45)
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- `
  --screenshot-genie ./qa/genie-effect.png --style glass --theme light --lang zh

# Launch interactive Studio Demo with Experimental Genie Effect enabled
dotnet run --project samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj -c Release -f net11.0 -- --genie
```

Available `--page` IDs: `overview`, `prostudio`, `buttons`, `inputs`, `menus`, `selectors`, `pickers`, `feedback`, `navigation`, `datagrid`, `charts`, `workspace`, `layouts`, `glass`.

---

## 7. Documentation Preview (VitePress) / 本地预览在线文档

```bash
npm install
npm run docs:dev      # Start live-reloading local Wiki server
npm run docs:build    # Verify zero broken links & production static build
```

---

## 8. Pull Request Workflow / PR 提交规范

1. Fork the repository and create a descriptive feature/fix branch from `main` (e.g. `feat/mac-breadcrumb-ellipsis` or `fix/win32-ime-candidate-pos`).
2. Keep commits clean and focused; follow Conventional Commit prefixes (`feat:`, `fix:`, `perf:`, `docs:`, `test:`, `refactor:`, `chore:`).
3. Add or update unit tests in `tests/MacUI.Sharp.Tests` for every behavior change or bug fix.
4. Complete every item in `.github/PULL_REQUEST_TEMPLATE.md` and attach **2x Retina screenshots** whenever visual output changes.
5. Be respectful and constructive in discussions — all contributors must abide by our [Code of Conduct](CODE_OF_CONDUCT.md).
