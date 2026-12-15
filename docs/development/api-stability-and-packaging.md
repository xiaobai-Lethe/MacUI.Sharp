# API 稳定性、打包规范与多目标支持矩阵

本文系统介绍 **MacUI.Sharp（`V1.0-BETA` / `1.0.0-beta.1`）** 的 7 个官方 NuGet 包矩阵与依赖拓扑、面向 `V0.9` → `V1.0-BETA` → `V1.0` 的 **SemVer 2.0 公共 API 稳定性承诺**、`EnablePackageValidation` 二进制兼容闸门、XML 文档随包分发、`[EditorBrowsable(EditorBrowsableState.Never)]` 底层互操作隐藏约定、`MacFrameworkInfo` 运行时元数据、NativeAOT / IL 裁剪保证，以及严格的 **5 目标框架（`net48;net8.0;net9.0;net10.0;net11.0`）** 与 **Windows（Win32）/ Linux（X11 & 原生 Wayland）** 平台支持边界。

---

## 1. 7 个官方 NuGet 包与依赖关系

MacUI.Sharp 将核心框架、Skia 渲染API、原生平台宿主、一键桌面聚合包、无头 UI 测试 SDK 与 `dotnet new` 脚手架拆分为 **7 个职责单一、单向无环的官方 NuGet 包**，全部遵循统一的发布版本号（当前为 `1.0.0-beta.1`）。

```mermaid
flowchart LR
    Desktop["MacUI.Sharp.Desktop<br/>一键桌面聚合包（推荐）"]
    Win32["MacUI.Sharp.Win32<br/>Windows (Win32) 平台后端"]
    Linux["MacUI.Sharp.Linux<br/>Linux (X11 / Wayland) 平台后端"]
    Headless["MacUI.Sharp.Headless<br/>无头 UI 测试 SDK"]
    Skia["MacUI.Sharp.Skia<br/>SkiaSharp 渲染API 后端"]
    Core["MacUI.Sharp<br/>纯托管核心框架（零原生依赖）"]
    Templates["MacUI.Sharp.Templates<br/>dotnet new 项目模板包"]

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
    Templates -. "生成项目默认引用" .-> Desktop
```

### 1.1 官方包明细与选型建议

| 包名 | 包类型 | 支持 TFM | 直接项目依赖 | 外部运行依赖 | 适用场景与安装命令 |
| :--- | :---: | :---: | :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | 桌面聚合包（推荐） | `net48`、`net8.0`–`net11.0` | `MacUI.Sharp`、`MacUI.Sharp.Skia`、`MacUI.Sharp.Win32`、`MacUI.Sharp.Linux` | 传递引入上述 4 个包 | **绝大多数跨平台桌面应用首选**：提供 `MacDesktopApp.Create()` 与 `.UseDesktopPlatform()` 零反射启动入口。<br/>`dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1` |
| **`MacUI.Sharp`** | 核心类库 | `net48`、`net8.0`–`net11.0` | 无 | `.NET 8–11` **零第三方依赖**；`net48` 仅编译期使用 `Microsoft.NETFramework.ReferenceAssemblies.net48`（`PrivateAssets=all`） | 编写与平台无关的自定义控件库、主题包、ViewModel 层或共享业务逻辑。<br/>`dotnet add package MacUI.Sharp --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Skia`** | 渲染API 后端 | `net48`、`net8.0`–`net11.0` | `MacUI.Sharp` | `SkiaSharp`、`SkiaSharp.HarfBuzz` 及 Win32 / Linux NativeAssets（`net48` 附带 `buildTransitive/net48/MacUI.Sharp.Skia.props`） | 提供 `IMacCanvas` / `IMacVectorCanvas` / `IMacCanvasSnapshotProvider` 的 SkiaSharp 渲染API 实现、HarfBuzz 排版、Liquid Glass SkSL 折射及 PNG/WebP/JPEG/SVG/PDF 离屏导出。<br/>`dotnet add package MacUI.Sharp.Skia --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Win32`** | Windows 宿主 | `net48`、`net8.0`–`net11.0` | `MacUI.Sharp`、`MacUI.Sharp.Skia` | `Avalonia.Angle.Windows.Natives`（`net48` 附带 `buildTransitive/net48/MacUI.Sharp.Win32.targets`） | 仅需面向 Windows 部署时单独引用，配合 `MacApp.Create().UseWin32()` 启动；内置无边框自绘、Win11 贴靠布局、Per-Monitor V2 DPI、Vista+ COM 文件框、OLE 拖放、UIA 无障碍与 ANGLE/WGL/Vulkan/DIBSection 呈现器。<br/>`dotnet add package MacUI.Sharp.Win32 --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Linux`** | Linux 宿主 | `net48`、`net8.0`–`net11.0` | `MacUI.Sharp`、`MacUI.Sharp.Skia` | **零额外第三方托管包**（按需动态 P/Invoke 系统 `libX11`、`libwayland-client`、`libdbus-1`、`libEGL`、`libGL`） | 仅需面向 Linux 部署时单独引用，配合 `MacApp.Create().UseLinux()` 启动；内置 X11 与原生 Wayland 协议栈、XDG Portal、D-Bus SNI 托盘、AT-SPI2 无障碍桥接与 EGL/GLX/SHM/软件呈现器。<br/>`dotnet add package MacUI.Sharp.Linux --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Headless`** | 无头测试 SDK | `net48`、`net8.0`–`net11.0` | `MacUI.Sharp`、`MacUI.Sharp.Skia` | **零窗口/显示服务器依赖**（不引用 Win32 或 Linux 宿主） | 在 Windows / Linux CI 容器中编写零窗口、零 `Xvfb`、确定性虚拟时钟驱动的 UI 自动化测试与 Golden PNG 快照回归。<br/>`dotnet add package MacUI.Sharp.Headless --version 1.0.0-beta.1` |
| **`MacUI.Sharp.Templates`** | `Template` 模板包 | 纯内容模板包（支持生成 `net48` / `net8.0`–`net11.0` 项目） | 无（`SuppressDependenciesWhenPacking=true`） | 无编译产物（`IncludeBuildOutput=false`） | 通过 `dotnet new macui-app` 与 `dotnet new macui-mvvm` 快速初始化标准桌面工程或 MVVM 多窗口工程（支持 `--aot` 开关）。<br/>`dotnet new install MacUI.Sharp.Templates::1.0.0-beta.1` |

### 1.2 打包卫生、符号与可溯源构建

全部官方包统一继承仓库根目录 `Directory.Build.props` 的发布配置，确保包体积干净、调试体验完整且构建结果可复现：

- **确定性构建与 SourceLink**：启用 `<Deterministic>true</Deterministic>`、`<PublishRepositoryUrl>true</PublishRepositoryUrl>` 与 `<EmbedUntrackedSources>true</EmbedUntrackedSources>`，配合 `<IncludeSymbols>true</IncludeSymbols>`、`<SymbolPackageFormat>snupkg</SymbolPackageFormat>` 与 Portable PDB，在 IDE 调试器中可直接单步步入对应的 GitHub 源码提交。
- **统一的包元数据资产**：所有 `.nupkg` 均随包附带双语 `NUGET_README.md`、高分辨率 `icon.png` 与 `MIT` 许可证文件 `LICENSE`。
- **`.NET Framework 4.8` 传递构建资产**：`MacUI.Sharp.Skia` 与 `MacUI.Sharp.Win32` 通过 `build/net48/` 与 `buildTransitive/net48/` 自动注入原生二进制部署规则（例如 `x64/x86/arm64` 下的 `av_libglesv2.dll` 与 Skia/HarfBuzz 原生 DLL），确保 `net48` 应用无需手动拷贝原生库即可直接运行。
- **模板版本号自动对齐**：`MacUI.Sharp.Templates` 在 `dotnet pack` 阶段通过内联 MSBuild 任务自动将 `macui-app` 与 `macui-mvvm` 模板 `.csproj` 中的 `MacUI.Sharp.Desktop` 引用版本号刷新为当前发布版本，彻底杜绝模板滞后。

---

## 2. SemVer 2.0 公共 API 稳定性承诺（`V0.9` → `V1.0-BETA` → `V1.0`）

MacUI.Sharp 遵循 **[Semantic Versioning 2.0.0（SemVer 2.0）](https://semver.org/lang/zh-CN/)**，并在通往 `V1.0` 正式版的三个里程碑阶段制定了清晰的公共 API 稳定性契约：

| 发布阶段 | 版本示例 | 公共 API 策略 | 允许的变更范围 |
| :--- | :---: | :--- | :--- |
| **`V0.9`（已完成）** | `0.9.0-rc.1`–`0.9.0-rc.4` | **1.0 前 API 清理、实战验证与收口** | 已完成 6 个核心类库程序集的公共 API 卫生清理、启用 `EnablePackageValidation`、补全 XML 文档、收拢底层互操作可见性、补齐 `MacFluentExtensions` 与 `MacFrameworkInfo`，并通过 `samples/MacNotes` 实战参考应用与 500 轮泄漏/压力验证门禁 |
| **`V1.0-BETA`（当前阶段）** | `1.0.0-beta.1` | **公共 API 正式冻结验证期** | 正式冻结 6 个类库包的全部公共类型、方法与事件签名；仅接受缺陷修复、平台回归补丁、性能调优、文档完善与向后兼容的增量 API，并在真实业务项目中执行二进制/源码兼容验证 |
| **`V1.0` 及 `1.x` 正式系列** | `1.0.0`、`1.1.0`、`1.1.1` | **严格 SemVer 2.0.0 稳定保障** | 严格区分 `PATCH` / `MINOR` / `MAJOR` 语义（见下方细则），所有 `1.x` 更新均保持向后二进制与源码兼容 |

### 2.1 `V1.0` 及后续版本的 SemVer 2.0 语义细则

1. **补丁版本（`1.x.y` → `1.x.(y+1)`）**：
   - 仅包含向后兼容的缺陷修复、操作系统更新适配补丁（如新版 Windows / Linux 桌面合成器兼容）、安全修复与零破坏性性能优化。
   - 不增删或修改公共类型签名，保证 100% 替换式二进制兼容。
2. **次版本（`1.x.y` → `1.(x+1).0`）**：
   - 允许以向后兼容的方式新增控件、新增 `MacFluentExtensions` 扩展方法、新增可选能力接口（如 `I*Capability`）或新增带默认值的可选参数重载（通过新增重载实现，避免直接修改既有方法签名破坏二进制调用点）。
   - 如确需淘汰某个公共成员，必须先标注 `[Obsolete("...")]` 并提供清晰替代方案，在**整个 `1.x` 主版本周期内保持可调用**，不会在次版本中直接删除。
3. **主版本（`2.0.0`）**：
   - 仅在主版本号递增时，允许移除在 `1.x` 中已标注 `[Obsolete]` 的过期 API 或引入必要的破坏性签名演进。

### 2.2 稳定性契约覆盖范围与内部边界

- **受稳定性承诺覆盖**：所有未标注 `[EditorBrowsable(EditorBrowsableState.Never)]` 且位于官方公开命名空间（如 `MacUI.Sharp.Abstractions`、`MacUI.Sharp.Controls`、`MacUI.Sharp.Core`、`MacUI.Sharp.Desktop`、`MacUI.Sharp.Diagnostics`、`MacUI.Sharp.Facades`、`MacUI.Sharp.Headless`、`MacUI.Sharp.Input`、`MacUI.Sharp.Layout`、`MacUI.Sharp.Localization`、`MacUI.Sharp.Primitives`、`MacUI.Sharp.Theme`、`MacUI.Sharp.Text`、`MacUI.Sharp.Binding`、`MacUI.Sharp.Animation`、`MacUI.Sharp.Skia` 等）的 `public` 类型与成员。
- **不在稳定性契约范围内**：
  - 标注了 `[EditorBrowsable(EditorBrowsableState.Never)]` 的底层原生互操作（Win32 / X11 / Wayland P/Invoke）与多目标兼容 polyfill 辅助类型；
  - 仅通过 `[InternalsVisibleTo]` 在官方程序集间共享的 `internal` 类型与成员。

---

## 3. `EnablePackageValidation` 二进制兼容闸门与 `[InternalsVisibleTo]`

自 `V0.9-RC2` 起，全部 **6 个核心类库项目**（`MacUI.Sharp`、`MacUI.Sharp.Skia`、`MacUI.Sharp.Win32`、`MacUI.Sharp.Linux`、`MacUI.Sharp.Desktop`、`MacUI.Sharp.Headless`）均已开启 .NET SDK 内置的包验证闸门：

```xml
<PropertyGroup>
  <EnablePackageValidation>true</EnablePackageValidation>
</PropertyGroup>
```

### 3.1 包验证闸门在 `dotnet pack` 阶段自动守卫什么

1. **跨 TFM 公共表面一致性校验**：自动比对同一包内 `net48`、`net8.0`、`net9.0`、`net10.0`、`net11.0` 五个目标框架导出的公共程序集表面，防止某一 TFM 下意外遗漏公共类型、方法或重载，确保多目标消费方切换 TFM 时无需重写业务代码。
2. **编译期与运行期资产契约检查**：校验打包产出的 `lib/<tfm>/` 引用契约与运行时程序集完全匹配，杜绝缺失依赖或错误的目标框架目录映射。
3. **版本基线二进制兼容闸门**：在 `V1.0` 发布后启用 `PackageValidationBaselineVersion`，自动针对上一正式版 `.nupkg` 运行 `Microsoft.DotNet.ApiCompat`（拦截 `CP0001`–`CP0020` 等破坏性二进制变更），从编译构建层把关 SemVer 2.0 承诺。

### 3.2 `[InternalsVisibleTo]` 最小暴露、自动化 API 卫生与 500 轮压力验证门禁

- **精准控制程序集边界**：`MacUI.Sharp` 仅向同仓官方程序集（`MacUI.Sharp.Skia`、`MacUI.Sharp.Win32`、`MacUI.Sharp.Linux`、`MacUI.Sharp.Desktop`、`MacUI.Sharp.Headless` 与 `MacUI.Sharp.Tests`）开放 `[InternalsVisibleTo]`，其余 5 个类库仅向 `MacUI.Sharp.Tests` 开放测试访问权限。框架内部的协作细节无需为了跨项目调用而被迫公开为 `public`。
- **6 程序集自动化公共 API 卫生测试**：`MacUI.Sharp.Tests` 内置面向全部 6 个核心程序集的自动化公共 API 卫生断言，持续核验公共类型命名规范、XML 文档产出完整性以及底层互操作类型的 `[EditorBrowsable(Never)]` 标注状态。
- **500 轮内存泄漏与压力验证套件（自 `V0.9-RC4` 引入）**：在全 5 个目标框架上连续执行 **500 轮**窗口根/复杂控件树创建与销毁、主题与语言热切、浮层开关、事件退订以及渲染API 缓存回收压测，验证长周期运行下的托管堆增长受控、渲染栈严格平衡（`SaveDepth == 0`）与零资源泄漏。
- **真实三栏参考应用 `MacNotes` 端到端验收**：仓库内置三栏仿 Apple Notes Markdown 笔记应用 **`samples/MacNotes`**（可通过 `dotnet run --project samples/MacNotes/MacNotes.csproj -f net10.0` 直接运行体验），在打包与发版前持续校验 `MacUI.Sharp.Desktop`、MVVM、零反射持久化、多窗口弹出、`F12` DevTools 与无头快照回归的协同稳定性。

---

## 4. 全包 XML 文档随包分发

`Directory.Build.props` 默认开启 `<GenerateDocumentationFile>true</GenerateDocumentationFile>`，因此全部 6 个类库 NuGet 包都会在每个目标框架目录（`lib/net48/`、`lib/net8.0/`、`lib/net9.0/`、`lib/net10.0/`、`lib/net11.0/`）下同步打包对应的 `MacUI.Sharp*.xml` 文档文件（`MacUI.Sharp.Templates` 为纯项目内容模板包，不含编译产物与 `.xml`）：

- **开箱即用的 IDE 悬浮文档**：在 Visual Studio、JetBrains Rider 与 VS Code（C# Dev Kit）中引用任意 MacUI.Sharp NuGet 包时，无需额外配置即可查看类型、属性、方法参数、异常与返回值说明。
- **全量注释审计与持续门禁**：自 `V0.9-RC2` 完成全部 7 个官方包及相关公共类型的 XML 文档审计与清理后，历经 `V0.9-RC4` 至当前 `V1.0-BETA` 持续以高严格构建配置（`TreatWarningsAsErrors=true`）守卫零失效 `<see cref="..."/>` 引用与零文档警告。

---

## 5. `[EditorBrowsable(Never)]` 底层互操作与 Polyfill 隐藏约定

在支持 `.NET Framework 4.8` 与无第三方原生封装的 Win32 / X11 / Wayland 平台后端时，极少数底层原生 P/Invoke 声明或跨 TFM 兼容辅助类型（例如 `MacUI.Sharp.Compatibility.MathHelper`、`MacUI.Sharp.Win32.Win32Native`、`MacUI.Sharp.Linux.X11Native`、`MacUI.Sharp.Linux.WaylandNative` 等）会作为平台基础设施存在。

为了保持日常代码补全列表的清爽，并明确区分稳定公共契约与底层实现细节，MacUI.Sharp 在 `V0.9-RC2` 中对这些底层互操作与多目标 polyfill 类型统一标注：

```csharp
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
```

- **对应用开发者的影响**：在引用 NuGet 包的业务项目中，IDE 默认 IntelliSense 自动隐藏这些底层类型，避免在输入 `Mac...` 或 `Win32...` 时被海量原生结构体、常量和 P/Invoke 签名干扰。
- **使用建议**：业务代码应始终通过稳定的高层公共抽象（如 `MacDesktopApp`、`MacApp`、`MacConfig`、`MacWindowManager`、`MacScreen`、`IRichClipboard`、`MacDragDrop`、`MacFileDialog` 及各 `I*Capability` 接口）接入桌面能力，而不应直接依赖带有 `[EditorBrowsable(Never)]` 标记的底层互操作类型。

---

## 6. NativeAOT 安全运行时元数据：`MacFrameworkInfo`

为方便桌面应用在**启动日志、崩溃报告、关于对话框与 DevTools 状态栏**中以零样板方式输出当前运行环境，`V0.9-RC2` 在核心库命名空间 **`MacUI.Sharp.Diagnostics`** 中新增了 NativeAOT 与 IL 裁剪完全安全的静态元数据入口 **`MacFrameworkInfo`**：

| 静态成员 | 类型 | 说明与示例值 |
| :--- | :--- | :--- |
| `Name` | `const string` | 框架规范名称（`"MacUI.Sharp"`） |
| `Version` | `string` | 规范化的核心程序集语义版本号（自动剥离 `+commitSha` 构建后缀，例如 `"1.0.0-beta.1"`） |
| `ProjectUrl` / `RepositoryUrl` | `const string` | 官方文档站与 GitHub 仓库地址 |
| `SupportedTargetFrameworks` | `IReadOnlyList<string>` | 官方支持的 5 个目标框架：`["net48", "net8.0", "net9.0", "net10.0", "net11.0"]` |
| `SupportedPlatforms` | `IReadOnlyList<string>` | 官方支持的桌面平台：`["Windows (Win32)", "Linux (X11 / Wayland)"]` |
| `OfficialPackages` | `IReadOnlyList<string>` | 全部 7 个官方 NuGet 包 ID 的有序只读列表 |
| `DefaultVisualStyleSummary` | `string` | 内置视觉风格摘要（`"Liquid Glass / Classic Sequoia"`） |
| `RenderingApiSummary` | `string` | 内置 SkiaSharp 渲染API 后端链摘要（`"SkiaSharp (ANGLE D3D11 / WGL / EGL / GLX / Software)"`） |
| `FormatDiagnosticBanner()` | `string` | 一键格式化单行诊断横幅，汇总名称、版本、当前平台、.NET 运行时、视觉风格与渲染API 摘要 |

```csharp
using System;
using MacUI.Sharp.Diagnostics;

// 1. 启动时向日志或控制台输出标准单行诊断横幅
// 示例输出：MacUI.Sharp 1.0.0-beta.1 | Windows (Win32) | .NET 10.0.0 | Liquid Glass / Classic Sequoia | SkiaSharp (ANGLE D3D11 / WGL / EGL / GLX / Software)
Console.WriteLine(MacFrameworkInfo.FormatDiagnosticBanner());

// 2. 在“关于”对话框或诊断面板中读取版本与官方包清单
string version = MacFrameworkInfo.Version;
string packages = string.Join(", ", MacFrameworkInfo.OfficialPackages);
```

关于在界面和工具链中结合 `MacFrameworkInfo.FormatDiagnosticBanner()` 与 `MacFluentExtensions` 的完整示例，请参见 [统一工具类与快捷入口](../usage/unified-helpers.md)。

---

## 7. NativeAOT 与 IL 裁剪兼容性保证

面向现代 `.NET 8 / 9 / 10 / 11` 桌面分发场景，MacUI.Sharp 将 **NativeAOT（`PublishAot=true`）** 与 **IL 裁剪（`PublishTrimmed=true`）** 视为一等公民，而非事后补丁：

1. **全 6 个类库包显式声明 AOT 与裁剪契约**：
   ```xml
   <IsTrimmable Condition="'$(TargetFramework)' != '' and $([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net8.0'))">true</IsTrimmable>
   <IsAotCompatible Condition="'$(TargetFramework)' != '' and $([MSBuild]::IsTargetFrameworkCompatible('$(TargetFramework)', 'net8.0'))">true</IsAotCompatible>
   ```
2. **零反射平台启动与单平台自动裁除**：
   - 使用 `MacDesktopApp.Create()`（或 `MacApp.Create().UseDesktopPlatform()`）时，框架在 `.NET 8–11` 上通过 `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()` 与 `[ModuleInitializer]` 静态注册当前平台宿主工厂；
   - ILLink 与 NativeAOT 在编译期执行常量折叠：发布 `win-x64` / `win-arm64` 时自动裁除全部 Linux（X11 / Wayland）后端代码，发布 `linux-x64` / `linux-arm64` 时自动裁除全部 Windows（Win32）后端代码。
3. **全栈零反射核心组件**：
   - Win32 现代文件框（`IFileOpenDialog` / `IFileSaveDialog`）、任务栏 `ITaskbarList3`、OLE 拖放与 UIA 无障碍均采用手工 COM vtable 与静态 P/Invoke，不依赖 `Marshal.GetObjectForIUnknown` 动态 COM 代理；
   - Linux X11 / 原生 Wayland / D-Bus SNI 托盘 / AT-SPI2 无障碍桥接全部基于纯托管 P/Invoke 与原生函数指针；
   - 核心层的 `MacIconCatalog`、`MacStyleSheet`、`MacDevToolsOverlay`、`MacFrameworkInfo` 及 `MacUI.Sharp.Headless` 测试 SDK 均遵循 NativeAOT / IL 裁剪零动态反射要求。
4. **双平台 NativeAOT 持续冒烟门禁**：仓库内的 `tests/MacUI.Sharp.AotSmoke` 在 Windows 与 Linux CI 上持续执行真实 `PublishAot=true` 发布与无警告运行验证。

详细发布命令与 `dotnet new macui-app --aot` 模板用法，请参见 [桌面平台能力、NativeAOT 与项目脚手架](../usage/v02-platform-and-dx.md)。

---

## 8. 严格 5 目标框架与 Windows / Linux 平台支持矩阵

### 8.1 官方目标框架矩阵（严格 5-TFM，不含 `netstandard2.0`）

全部 6 个官方类库包均严格多目标编译至以下 **5 个目标框架**（统一定义于 `Directory.Build.props` 的 `<MacUITargetFrameworks>`）：

| 目标框架（TFM） | 运行时家族 | NativeAOT / IL 裁剪 | 典型定位 |
| :--- | :--- | :---: | :--- |
| **`net48`** | .NET Framework 4.8 | 不适用（传统 CLR） | 存量 Windows 企业客户端、工控与内网离线环境无缝升级现代 UI |
| **`net8.0`** | .NET 8 (LTS) | 完整支持 | 长期支持生产桌面应用（Windows & Linux） |
| **`net9.0`** | .NET 9 (STS) | 完整支持 | 现代 .NET 桌面应用与高性能 NativeAOT 发布 |
| **`net10.0`** | .NET 10 (LTS) | 完整支持 | 推荐默认开发与 `dotnet new` 模板目标框架 |
| **`net11.0`** | .NET 11 | 完整支持 | 前沿 .NET 运行时与编译器优化抢先兼容 |

**为什么刻意不发布 `netstandard2.0` 目标？**

- `.NET Framework 4.8` 消费方直接命中原生 **`net48`** 资产，享受专属 `buildTransitive/net48/*.props/.targets` 与经过实机验证的 `net48` 兼容路径，无需承担 `netstandard2.0` 桥接垫片开销；
- `.NET 8–11` 消费方直接命中各自现代 TFM 资产，完整释放 `IsTrimmable`、`IsAotCompatible`、`[ModuleInitializer]`、`[UnmanagedCallersOnly]`、`[UnsafeAccessor]`、`OperatingSystem.IsWindows()/IsLinux()` 编译期裁剪与 `Span<T>` 零分配热路径，而不受 `netstandard2.0` 最低公分母 API 集合的掣肘。

### 8.2 官方桌面平台与渲染API 支持矩阵

MacUI.Sharp **专注且仅面向 Windows 与 Linux 桌面平台**，不维护 macOS 平台后端，将全部工程精力投入到 Windows 与 Linux 上极致还原 macOS 视觉与交互体验：

| 操作系统 | 原生窗口后端 | 图形渲染API 优先级与自愈回退 | 无头 CI 测试（`MacUI.Sharp.Headless`） |
| :--- | :--- | :--- | :---: |
| **Windows**（Windows 10 / 11，x64 / x86 / ARM64） | `MacUI.Sharp.Win32`（纯 Win32 + DWM + Imm32 + UIA） | `ANGLE EGL (Direct3D 11)` → `WGL (OpenGL)` → `[可选 Vulkan]` → `GDI DIBSection` 零拷贝软件兜底 | 支持（零窗口 / 零 GPU） |
| **Linux**（主流发行版，x64 / ARM64） | `MacUI.Sharp.Linux`（**X11** 与 **原生 Wayland** 双协议栈 + XIM/text-input-v3 + XDG Portal + AT-SPI2） | **Wayland**：`WaylandEgl` → `WaylandShm` → `Software`<br/>**X11**：`EGL` → `GLX` → `[可选 Vulkan]` → `XPutImage` 零拷贝软件兜底 | 支持（零 `Xvfb` / 零合成器 / 零 GPU） |

---

## 延伸阅读

- [快速上手指南（Getting Started）](../usage/getting-started.md)
- [核心架构与渲染API](./architecture.md)
- [Win32 & Linux (X11/Wayland) 平台后端](./platform-backends.md)
- [统一工具类与快捷入口](../usage/unified-helpers.md)
- [无头自动化测试与内置 F12 开发者工具](../usage/headless-and-devtools.md)
- [桌面平台能力、NativeAOT 与项目脚手架](../usage/v02-platform-and-dx.md)
- [常见问题与排错手册](../help/faq-and-troubleshooting.md)
