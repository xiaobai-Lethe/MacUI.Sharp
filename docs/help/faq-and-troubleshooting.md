# 常见问题与排错手册 (FAQ & Troubleshooting)

本文整理了使用 **MacUI.Sharp（`V0.7-RC4` / `0.7.0-rc.4`）** 时的常见问题与排查方法，涵盖 NativeAOT / 裁剪启动、`.NET Framework 4.8` 精简部署、6 包 NuGet 架构与打包验证、Win32 与 Linux（X11 / 原生 Wayland）渲染API 诊断、Windows GPU TDR 自愈与 Windows 11 贴靠布局、多显示器高分屏与中文 IME、Wayland 分数缩放与 XDG Desktop Portal、X11 非拉丁键盘快捷键、虚拟机驱动黑名单、Linux 系统托盘与 KDE 主题同步、富格式剪贴板、大列表虚拟化、弹出层定位、字体回退、xUnit v3 测试、实验性 Genie 最小化效果、多语言热切换、按需渲染与双向滚动。

---

## 目录

1. [NativeAOT / 裁剪（Trimming）启动排错（`MacDesktopApp.Create()` 与 `.UseDesktopPlatform()`）](#_1-nativeaot-裁剪-trimming-启动排错-macdesktopapp-create-与-usedesktopplatform)
2. [`.NET Framework 4.8` 部署、精简输出与编译检查清单](#_2-net-framework-4-8-部署、精简输出与编译检查清单)
3. [6 包 NuGet 架构、符号包与多框架分发指南](#_3-6-包-nuget-架构、符号包与多框架分发指南)
4. [Win32 渲染API（ANGLE D3D11 / WGL / Software）选择、多屏高 DPI 与中文 IME](#_4-win32-渲染api-angle-d3d11-wgl-software-选择、多屏高-dpi-与中文-ime)
5. [Linux X11 vs 原生 Wayland、XDG Desktop Portal 与 Zenity 4.0](#_5-linux-x11-vs-原生-wayland、xdg-desktop-portal-与-zenity-4-0)
6. [虚拟机、远程桌面与老旧核显（`llvmpipe` / `SVGA3D`）自动恢复](#_6-虚拟机、远程桌面与老旧核显-llvmpipe-svga3d-自动恢复)
7. [富格式剪贴板（`IRichClipboard`）与无头单元测试](#_7-富格式剪贴板-irichclipboard-与无头单元测试)
8. [十万行 `MacDataGrid` 与 `MacVirtualListView` 虚拟化性能调优](#_8-十万行-macdatagrid-与-macvirtuallistview-虚拟化性能调优)
9. [`MacPopupLayer` Z-Order 层级、跨窗独立 OS 浮层与轻关闭排错](#_9-macpopuplayer-z-order-层级、跨窗独立-os-浮层与轻关闭排错)
10. [字体与中日韩（CJK）文本回退、HarfBuzz 排版说明](#_10-字体与中日韩-cjk-文本回退、harfbuzz-排版说明)
11. [构建与 xUnit v3 测试常见问题](#_11-构建与-xunit-v3-测试常见问题)
12. [实验性功能：macOS 神奇最小化 / 恢复效果（Genie Effect）常见问题](#_12-实验性功能-macos-神奇最小化-恢复效果-genie-effect-常见问题)
13. [自定义 `MacLocalization` 多语言字典与实时热切换](#_13-自定义-maclocalization-多语言字典与实时热切换)
14. [按需渲染节能（`RenderOnDemand`）与自定义控件动画唤醒](#_14-按需渲染节能-renderondemand-与自定义控件动画唤醒)
15. [双向滚动（`MacScrollViewer`）与独立水平 `MacScrollBar` 常见误区](#_15-双向滚动-macscrollviewer-与独立水平-macscrollbar-常见误区)
16. [Linux 系统托盘可见性与 KDE Plasma 深浅色主题同步排错](#_16-linux-系统托盘可见性与-kde-plasma-深浅色主题同步排错)

---

## 1. NativeAOT / 裁剪（Trimming）启动排错（`MacDesktopApp.Create()` 与 `.UseDesktopPlatform()`）

MacUI.Sharp 全部 5 个运行时库包在 **`.NET 8 / 9 / 10 / 11`** 上均已启用 `IsTrimmable=true` 与 `IsAotCompatible=true`，可直接配合 `<PublishTrimmed>true</PublishTrimmed>` 或 `<PublishAot>true</PublishAot>` 发布原生可执行文件。

### Q1：为什么裸调用 `MacApp.Create()...Run()` 在开启裁剪或 NativeAOT 后启动失败？

当应用启用 `<PublishAot>true</PublishAot>` 或 `<PublishTrimmed>true</PublishTrimmed>` 时，直接写裸 `MacApp.Create().UseContent(...).Run()` 往往会在启动瞬间抛出：

```text
System.InvalidOperationException: Unable to locate Win32PlatformHost.
Reference MacUI.Sharp.Win32 (and register via UseWin32()/MacPlatformRegistry for NativeAOT)
or supply a host via MacApp.Create().UseHost(...).
```

原因很直接：
1. `MacApp.Create()` 定义在纯核心包 `MacUI.Sharp` 中，它本身不直接硬引用 `MacUI.Sharp.Win32` 或 `MacUI.Sharp.Linux`。
2. 在普通 JIT 模式下，如果业务代码没有显式注册平台宿主，`MacApp.CreateDefaultPlatformHost()` 会尝试通过反射加载 `MacUI.Sharp.Win32.Win32PlatformHost` 或 `MacUI.Sharp.Linux.LinuxPlatformHost`。
3. 一旦开启 **NativeAOT**（`RuntimeFeature.IsDynamicCodeSupported == false`），反射回退路径会被直接跳过；而在 **ILLink 裁剪** 模式下，如果入口代码没有任何静态引用指向平台后端程序集，链接器会认为该程序集未被使用并将其（连同它的 `[ModuleInitializer]`）一并裁掉。

### Q2：NativeAOT / 裁剪发布应该如何正确引导启动？

根据你的包引用方式二选一即可，全程零反射且保持裁剪零警告：

```csharp
// 方式 A（推荐）：安装了聚合包 MacUI.Sharp.Desktop 时，直接使用 MacDesktopApp.Create()
using MacUI.Sharp.Desktop;

MacDesktopApp.Create()
    .UseTitle("NativeAOT 桌面应用")
    .UseSize(960, 640)
    .UseContent(root => BuildMainView(root))
    .Run();

// 方式 B：保留 MacApp.Create() 写法，显式追加 .UseDesktopPlatform()
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;

MacApp.Create()
    .UseDesktopPlatform()
    .UseTitle("NativeAOT 桌面应用")
    .UseContent(root => BuildMainView(root))
    .Run();
```

- **自动裁掉未使用的另一操作系统后端**：在 `.NET 8+` 上，`MacDesktopApp.Create()` 与 `.UseDesktopPlatform()` 内部直接通过 `OperatingSystem.IsWindows()` / `OperatingSystem.IsLinux()` 搭配 `[MethodImpl(MethodImplOptions.NoInlining)]` 进行分发。发布 `win-x64` 时，ILLink 与 NativeAOT 会常量折叠并彻底裁掉 `MacUI.Sharp.Linux`；发布 `linux-x64` 时则会彻底裁掉 `MacUI.Sharp.Win32`，避免无用代码进入产物体积。
- **按需单装平台包时的写法**：若只引用了单平台模块包（例如仅 Windows 项目引用 `MacUI.Sharp.Win32`），请对应调用 `MacApp.Create().UseWin32()`（`using MacUI.Sharp.Win32;`）或 `MacApp.Create().UseLinux()`（`using MacUI.Sharp.Linux;`）。

更多引导示例请参见 [统一快捷封装指南](../usage/unified-helpers.md)。

---

## 2. `.NET Framework 4.8` 部署、精简输出与编译检查清单

MacUI.Sharp 直接支持 `net48` 目标，让现有 `.NET Framework 4.8` 项目无需更换运行时即可接入。发布前建议核对以下事项：

### 2.1 编译期检查（开发机与 CI）

- **无需本地安装 .NET 4.8 Developer Pack**：仓库根 `Directory.Build.props` 已针对 `net48` 自动引用 `Microsoft.NETFramework.ReferenceAssemblies.net48`（`PrivateAssets="all"`），因此可在 Windows 10/11 或 Linux CI 服务器上直接执行：
  ```bash
  dotnet build MacUI.Sharp.sln -f net48 -c Release
  ```
- **避免调用仅在 .NET 5/8+ 提供的 BCL API**：业务代码若同样编译面向 `net48`，请遵循以下兼容写法：

| 仅限 .NET 5/8+（`net48` 不可用） | 推荐的跨框架兼容写法 |
| :--- | :--- |
| `Math.Clamp` / `Math.Cbrt` | `MacUI.Sharp.Compatibility.MathHelper.Clamp` / `Cbrt` / `Lerp` |
| `str.Contains("abc", StringComparison.OrdinalIgnoreCase)` | `str.IndexOf("abc", StringComparison.OrdinalIgnoreCase) >= 0` |
| `str.Replace(old, new, StringComparison.OrdinalIgnoreCase)` | 手写 `IndexOf` 循环或区分大小写 `str.Replace(old, new)` |
| `str[..n]` / `arr[^1]` 范围切片 | `str.Substring(0, n)` / `arr[arr.Length - 1]` |
| `dict.GetValueOrDefault(key)` / `dict.TryAdd(k, v)` | `dict.TryGetValue(key, out var val)` / `if (!dict.ContainsKey(k)) dict[k] = v;` |
| `HashCode.Combine(...)` | 手动素数乘法组合（`unchecked((h * 397) ^ v)`） |
| `OperatingSystem.IsWindows()` / `IsLinux()` | `MacUI.Sharp.Platform.PlatformInfo.IsWindows` / `IsLinux` |
| `DateOnly` / `TimeOnly` | `DateTime` / `TimeSpan` |
| C# 8 接口默认实现（Default Interface Methods） | 改用抽象基类方法或静态扩展方法 |

### 2.2 精简输出：自动排除 Linux `.so` 与 macOS `.dylib`（自 `V0.5-RC2` 起）

早期 `.NET Framework 4.8`（纯 Windows 运行时）项目在引用 SkiaSharp / HarfBuzzSharp 时，输出目录往往会附带超过 200 MB 无法在 Windows 上运行的 Linux `.so` 和 macOS `.dylib` 原生二进制。自 **`V0.5-RC2`** 起，框架已默认完成构建期自动瘦身，直接为每个 `net48` 构建和发布目录减少约 **201.5 MB** 无效体积：

- **自动排除 Linux `.so`**：`MacUI.Sharp.Skia` 在 `net48` 目标下已条件排除 `SkiaSharp.NativeAssets.Linux` 与 `HarfBuzzSharp.NativeAssets.Linux`。
- **自动排除 macOS `.dylib`**：`MacUI.Sharp.Skia` 通过 `buildTransitive/net48/MacUI.Sharp.Skia.props` 默认设置 `ShouldIncludeNativeSkiaSharpMacOS=false` 与 `ShouldIncludeNativeHarfBuzzSharpMacOS=false`，在编译、本地拷贝与 `dotnet publish` 阶段自动过滤 `libSkiaSharp.dylib` 和 `libHarfBuzzSharp.dylib`。
- **自动按架构部署 ANGLE D3D11**：`MacUI.Sharp.Win32` 通过 `buildTransitive/net48/MacUI.Sharp.Win32.targets` 自动将 `av_libglesv2.dll` 按 `x64/`、`x86/`、`arm64/` 分目录复制，规避 `Avalonia.Angle.Windows.Natives` 在 `net48` AnyCPU 下仅拷贝 `x86` 版本导致 64 位进程加载失败的问题。
- **聚合包完整传递**：`MacUI.Sharp.Desktop` 对全部子包均配置了 `PrivateAssets="none"`，通过一键聚合包安装的项目同样自动享受上述精简与分架构部署规则。

### 2.3 运行期部署核对表（目标客户机）

| 检查项 | 预期文件 / 配置 | 缺失或错配时的现象与处理 |
| :--- | :--- | :--- |
| **Skia / HarfBuzz 原生库** | 输出目录 `x64/`、`x86/` 或 `arm64/`（或 `runtimes/win-{arch}/native/`）存在 **`libSkiaSharp.dll`** 与 **`libHarfBuzzSharp.dll`** | 缺失会抛出 `DllNotFoundException: libSkiaSharp`；确认消费端项目使用 `<PackageReference>` 或 SDK-style `.csproj` 且未手动过滤 Windows native 资产 |
| **ANGLE D3D11 原生库** | 输出目录 `x64/` / `x86/` / `arm64/` 或 `runtimes/win-{arch}/native/` 存在 **`av_libglesv2.dll`** | 缺失**不会崩溃**，会自动降级至原生 WGL 或 GDI `DIBSection` 软件渲染API；完整随行分发可获得最稳定的 Direct3D 11 硬件加速表现 |
| **明确进程位数** | 可执行项目 `.csproj` 显式配置 `<Prefer32Bit>false</Prefer32Bit>` 或 `<PlatformTarget>x64</PlatformTarget>` | 若 `net48` 默认以 `AnyCPU + Prefer32Bit=true` 启动为 32 位进程却只打包了 64 位 DLL，会触发 `BadImageFormatException` |
| **高 DPI 清单与配置** | 在 `.csproj` 配置 `app.manifest`（声明 `PerMonitorV2`）并保留 `App.config` 的 `DpiAwareness` 配置 | 避免 Windows 125%/150%/200% 缩放下窗口首帧被系统虚拟化拉糊 |
| **发布产物校验** | 执行 `dotnet publish -f net48 -c Release -o ./publish-net48` 并核查目录内仅含所需架构的 Windows `.dll`、`.exe.config` 且不含 `.so` / `.dylib` | 制作 MSI / Inno Setup / ZIP 安装包时请保留对应架构子目录 |

---

## 3. 6 包 NuGet 架构、符号包与多框架分发指南

MacUI.Sharp（当前预发布版本 **`V0.7-RC4` / `0.7.0-rc.4`**）采用 **6 包 NuGet 架构**：由 1 个推荐一键桌面聚合包 + 4 个按需模块化库包 + 1 个官方项目模板包组成。前 5 个运行时库包均同时包含 `.NET Framework 4.8` 及 `.NET 8–11`（`net48;net8.0;net9.0;net10.0;net11.0`）程序集、XML 文档、双语 **`NUGET_README.md`**、`icon.png`、`LICENSE`、SourceLink 源码索引以及 `.snupkg` 调试符号包。

| NuGet 包 | 定位与依赖关系 | 原生依赖与附加特性 |
| :--- | :--- | :--- |
| **`MacUI.Sharp.Desktop`** | **一键桌面聚合包（推荐）**：聚合 `MacUI.Sharp` + `Skia` + `Win32` + `Linux`（`PrivateAssets="none"`） | 提供零反射 `MacDesktopApp.Create()` / `.UseDesktopPlatform()`，NativeAOT 裁剪自动剔除另一操作系统后端 |
| **`MacUI.Sharp`** | 纯托管核心框架（零第三方依赖） | 主题、布局、125 个控件、342 个内置矢量图标、MVVM 绑定、拖拽/富剪贴板抽象与统一快捷封装 |
| **`MacUI.Sharp.Skia`** | 依赖 `MacUI.Sharp` | SkiaSharp 渲染API、HarfBuzz 复杂文字塑形、液态玻璃毛玻璃；`.NET 8–11` 传递 Win32/Linux 原生资产，`net48` 仅含 Win32 资产并自动剔除 macOS `.dylib` |
| **`MacUI.Sharp.Win32`** | 依赖 `MacUI.Sharp`、`MacUI.Sharp.Skia` | 自动传递 `Avalonia.Angle.Windows.Natives`（`net48` 通过 `buildTransitive` 自动分架构复制 `av_libglesv2.dll`） |
| **`MacUI.Sharp.Linux`** | 依赖 `MacUI.Sharp`、`MacUI.Sharp.Skia` | 对接系统 `libX11` / `libwayland-client` / `libEGL` / `libGL`，支持 X11 与原生 Wayland、XDG Portal、Xdnd、XIM 与托盘 |
| **`MacUI.Sharp.Templates`** | 官方 `dotnet new` 脚手架模板包（`macui-app` / `macui-mvvm`） | 纯内容模板包（无构建 DLL 输出与 `.snupkg`），打包时自动写入对应版本号 |

### 3.1 快速安装与本地打包

```bash
# 推荐：新项目一键安装全部桌面能力
dotnet add package MacUI.Sharp.Desktop --version 0.7.0-rc.4

# 或安装官方 dotnet new 脚手架模板
dotnet new install MacUI.Sharp.Templates::0.7.0-rc.4

# 本地打包全部 6 个 Release NuGet 包（库包附带 .snupkg 符号包）
dotnet pack MacUI.Sharp.sln -c Release -o ./artifacts/nupkg

# 若本机未安装 .NET 11 预览版 SDK，可临时裁剪打包目标框架集合
dotnet pack MacUI.Sharp.sln -c Release -o ./artifacts/nupkg -p:MacUITargetFrameworks="net48;net8.0;net9.0;net10.0"
```

### 3.2 NuGet 分发常见排查

- **问题：老旧 `.NET Framework 4.8` 项目安装后未自动复制 `libSkiaSharp.dll` 或 `av_libglesv2.dll`？**
  - 检查消费端项目是否仍在使用传统 `packages.config`。建议改用 `<PackageReference>` 或 SDK-style `.csproj`，MSBuild 才会完整执行 `buildTransitive/net48/*.props` 与 `*.targets`。
- **问题：只发布 Windows 应用时，用 `MacUI.Sharp.Desktop` 会不会把 Linux 依赖带进发布包？**
  - 在 `.NET 8–11` 下开启裁剪或 NativeAOT 搭配 `MacDesktopApp.Create()` / `.UseDesktopPlatform()`，未使用的平台程序集会自动裁掉；如果是非裁剪的精简 Windows 部署，也可按需仅引用 `MacUI.Sharp.Win32`（会自动传递 `MacUI.Sharp` 与 `MacUI.Sharp.Skia`）。
- **问题：如何检查 `.nupkg` 内部是否包含全部 5 个 TFM、`NUGET_README.md`、`icon.png` 与 `LICENSE`？**
  - `.nupkg` 是标准 ZIP 归档，可在 PowerShell 中直接查看包内条目：
    ```powershell
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::OpenRead(".\artifacts\nupkg\MacUI.Sharp.0.7.0-rc.4.nupkg").Entries.FullName
    ```

---

## 4. Win32 渲染API（ANGLE D3D11 / WGL / Software）选择、多屏高 DPI 与中文 IME

### 4.1 Win32 渲染API 优先级、诊断与切换

`Win32PresenterFactory` 默认按以下优先级探测并自动回退，确保不会因厂商显卡驱动缺陷而启动崩溃：

| 优先级 | 渲染API（`RenderBackendType`） | 底层实现与适用场景 |
| :--- | :--- | :--- |
| **1（默认首选）** | `AngleEgl` | 通过随包分发的 `av_libglesv2.dll` 将 OpenGL ES / EGL 转译为原生 **Direct3D 11**，兼容性、低功耗与高刷帧率综合表现最稳 |
| **2** | `Wgl` | 原生 OpenGL（`opengl32.dll` + `gdi32.dll`），自动经过 `GpuDriverBlacklist` 过滤基础软件驱动 |
| **3（可选）** | `Vulkan` | 仅当 `MacPlatformOptions.EnableVulkan = true` 时在降级到 `Software` 前探测 `vulkan-1.dll` |
| **兜底保证** | `Software` | Win32 GDI `CreateDIBSection` 32 位 BGRA 共享位图 + `BitBlt`，零 GPU 依赖，100% 适用于 RDP、虚拟机和无显卡环境 |

可在窗口创建后读取 `IPlatformWindow.ActiveBackend` 与 `IPlatformWindow.BackendDiagnostics` 定位当前实际命中的渲染API及每个候选后端的尝试原因：

```csharp
var diag = window.BackendDiagnostics;
Console.WriteLine($"Active Backend: {diag.SelectedBackend} — {diag.RendererDescription}");
foreach (var item in diag.Attempts)
{
    Console.WriteLine($"  {item.Backend}: {(item.Succeeded ? "SUCCEEDED" : "FAILED")} ({item.Reason})");
}
```

如需强制使用 CPU 软件渲染API 或自定义优先级顺序（例如优先测试原生 WGL）：

```csharp
// 强制 CPU 软件渲染API（排查显卡驱动或做确定性像素对比）
var softwareOptions = new MacPlatformOptions
{
    PreferredBackends = new[] { RenderBackendType.Software }
};

// 自定义顺序：WGL -> ANGLE D3D11 -> Vulkan -> Software
var customOptions = new MacPlatformOptions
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

#### Showcase Demo 命令行诊断参数速查

```bash
# 以英文界面启动、开启实验性 Genie 效果并直接进入 Pro Studio 页
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --lang en --genie --page prostudio

# 强制软件渲染API / 开启 Vulkan 探测 / 显示实时性能 HUD / 解锁动画帧率
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --software --show-hud
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --vulkan --fps unlimited --perf-mode high

# Linux 下显式优先启用原生 Wayland
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --wayland

# 离屏软件导出单页或全部 14 页 2x Retina PNG（无需显示器或 GPU）
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --theme dark --style glass --screenshot out/dark-glass.png
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --screenshot-all out/gallery
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --screenshot-genie out/genie.png
```

### 4.2 多显示器高分屏（Per-Monitor V2 DPI）与清晰度排查

Windows 在 125% / 150% / 200% 及多屏混合缩放下，必须让进程在最早阶段声明 **Per-Monitor V2 DPI 感知**，否则系统会按 100% 绘制再拉大导致界面发虚：

1. **添加 `app.manifest`**（官方模板与 `samples/MacUI.Sharp.Demo/app.manifest` 均已内置）：
   ```xml
   <application xmlns="urn:schemas-microsoft-com:asm.v3">
     <windowsSettings>
       <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
       <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2, PerMonitor</dpiAwareness>
     </windowsSettings>
   </application>
   ```
   并在 `.csproj` 中启用：
   ```xml
   <ApplicationManifest Condition="'$(OS)' == 'Windows_NT'">app.manifest</ApplicationManifest>
   ```
2. **`.NET Framework 4.8` 项目同时补充 `App.config`**：
   ```xml
   <configuration>
     <System.Windows.Forms.ApplicationConfigurationSection>
       <add key="DpiAwareness" value="PerMonitorV2" />
       <add key="EnableWindowsFormsHighDpiAutoResizing" value="true" />
     </System.Windows.Forms.ApplicationConfigurationSection>
   </configuration>
   ```
3. **文字清晰度控制（`MacTextRenderingMode`）**：框架默认采用 `MacTextRenderingMode.Auto`（不透明 GPU/软件窗口启用 ClearType 亚像素 + 物理像素基线对齐；在透明离屏 `SaveLayer` 或 Mica/Acrylic 半透明合成层内自动切换为灰度抗锯齿，消除文字彩边）。也可按需调整：
   ```csharp
   using MacUI.Sharp.Desktop;

   MacDesktopApp.Create()
       .UseHighDpi(true)
       .UseTextRendering(MacTextRenderingMode.ClearTypeGridFit)
       .UseContent(root => BuildMainView(root))
       .Run();

   // 或运行时随时切换并立即重绘所有窗口
   MacConfig.SetTextRenderingMode(MacTextRenderingMode.AntiAliasGridFit);
   ```

| 症状 | 原因分析 | 处理建议 |
| :--- | :--- | :--- |
| 125% / 150% / 200% 缩放下文字发虚 | 缺少 `app.manifest` 的 `PerMonitorV2` 声明，或可执行文件“属性 → 兼容性 → 更改高 DPI 设置”勾选了旧版系统缩放覆盖 | 补齐 `app.manifest`（`net48` 同时补齐 `App.config`），保持 `EnablePerMonitorDpi = true` 并关闭兼容性 DPI 覆盖 |
| 拖动到不同 DPI 副屏后尺寸、最大化边界或浮层错位 | 自定义宿主未监听 `WM_DPICHANGED`，或使用了旧版未修正非原点副屏工作区计算的版本 | 升级至 **`V0.5-RC4` 及以上版本** 并使用内置 `Win32PlatformHost`：已全面修复非原点/混合 DPI 副屏最大化边界（含自动隐藏任务栏留边）与独立 OS 浮层弹窗（`Win32OsPopupWindow`）的跨屏 DPI 定位及 `TopMost` 层级同步 |
| 窗口四角出现黑色缺口或双层锯齿圆角 | 不透明 Win32 窗口在 Windows 11 DWM 原生圆角内叠加二次裁切 | 框架已自动区分处理：不透明 Win32 窗口交由 Windows 11 DWM 原生平滑圆角裁切，Linux ARGB 窗口与离线 PNG 截图保留透明超椭圆圆角 |
| 半透明卡片或淡入淡出层文字边缘泛彩 | 透明 `SaveLayer` 中残留 LCD ClearType 次像素混合 | 自 `V0.5-RC3` 起 Skia 渲染API 已在透明离屏层自动切换灰度抗锯齿，同时保留不透明 GPU 窗口的锐利 ClearType |
| 1px 分割线在 125% / 150% 下粗细不均 | 自定义绘制未兼顾非整数缩放 | 绘制细线时建议使用 `1f` 或 `0.5f` 逻辑线宽并配合柔和透明度（如 `MacColor.FromRgba(0, 0, 0, 0.12)`） |

### 4.3 Win32 中文 / CJK IME（`imm32.dll`）与 Emoji 输入排查

`Win32Window` 完整对接 `imm32.dll`：
- **候选框实时跟随**：焦点变化或光标移动时，`MacWindowRoot.SyncImeCaretRect()` 读取 `FocusedElement.GetImeCaretRect()`（DIP 坐标），换算为物理像素后调用 `ImmSetCompositionWindow` 与 `ImmSetCandidateWindow` 贴合光标下方，适配微软拼音、搜狗、微信输入法等常见输入法。
- **内联预编辑与组合窗自动切换**：按控件是否实现 `IImeCompositionCapability` 动态决定内联下划线预编辑或系统组合窗（覆盖 `MacTextField`、`MacTextArea`、`MacCodeEditor`、`MacCommandPalette`、`MacDataGrid`、`MacAutoCompleteBox`、`MacEditableComboBox`、`MacTagInput`、`MacPropertyGrid`、`MacNumericUpDown` 等编辑控件）；同窗口焦点切换时通过 `RefreshImeCompositionMode()` 即时刷新，不残留旧位置。
- **四字节 Emoji 支持**：通过 `WM_CHAR` UTF-16 代理对拼装完整输入 Emoji 与扩展汉字。

**常见异常排查**：
1. 输入中文时候选框停在屏幕左上角：确认自定义编辑控件已获焦点（`root.FocusManager.FocusedElement != null`）并覆写了 `GetImeCaretRect()` 返回光标 DIP 矩形。
2. 无法打出中文或按键丢失：如果你自行编写了外层 Win32 消息循环，**切勿漏掉 `TranslateMessage(ref msg)`**。

### 4.4 Windows GPU TDR / 驱动重置与远程桌面重连自愈

- **Q1：遇到显卡驱动重置（TDR）、热更新驱动、休眠唤醒或远程桌面（RDP）重连时，窗口会黑屏或崩溃吗？**
  - **不会崩溃。** 自 **Series 0.7** 起，`Win32AngleEglPresenter` 与 `Win32WglPresenter` 均内置了有界自愈恢复与透明软件兜底机制：
    1. **实时检测设备丢失**：ANGLE D3D11（`Win32AngleEglPresenter`）在 `eglMakeCurrent` / `eglSwapBuffers` 期间监控 `EGL_CONTEXT_LOST`（`0x300E`）、`EGL_BAD_SURFACE`（`0x300D`）、`EGL_BAD_CONTEXT`（`0x3006`）以及 Skia `GRContext` 丢失状态；原生 WGL（`Win32WglPresenter`）通过 `glGetGraphicsResetStatusARB` / `glGetGraphicsResetStatus`、`wglMakeCurrent` 与 `SwapBuffers` 持续检测重置。
    2. **有界原地重建 GPU 上下文**：检测到上下文丢失后，呈现器会在有限重试预算内（**10 秒滑动窗口最多 3 次**）释放失效句柄并原地重建 EGL/WGL 上下文与 Skia `GRContext`，恢复后递增 `DeviceResetCount`、触发 `DeviceLossRecovered` 事件并立刻重绘当前帧。
    3. **无缝回退零拷贝 Software DIB 渲染API**：若硬件驱动持续异常（呈现器耗尽重试预算触发 `UnrecoverableDeviceLoss`，或 `Win32Window` 连续 **3 次** 重建后仍发生上下文丢失），窗口会自动切换至 **`Win32SoftwarePresenter`**——Skia 直接光栅化至持久化 `CreateDIBSection` 共享内存（零像素二次拷贝）并仅经 `BitBlt` 提交脏矩形，业务状态与用户操作全程不中断。
  - **排查建议**：
    - 读取 `window.ActiveBackend` 与 `window.BackendDiagnostics`，即可确认当前是否仍运行在 GPU 后端或已自动回退到 `Software`（`Skia Software Raster (Win32 Zero-Copy DIB BitBlt)`）。
    - 若某台机器在 RDP 切换或双显卡热插拔时反复触发回退，可先用 `--software` 验证是否为驱动自身故障，并检查 Windows 事件查看器中 `Display`（Event ID 4101）显卡驱动 TDR 记录及更新显卡驱动。

### 4.5 Windows 11 贴靠布局（Snap Layouts）与绿色缩放交通灯（`EnableSnapLayoutHitTest`）

- **Q1：在 Windows 11 上将鼠标悬停在绿色缩放交通灯按钮上时，为什么没有弹出原生贴靠布局（Snap Layouts）浮层？**
  - Series 0.7 默认开启 Windows 11 贴靠布局支持（`MacWindowRoot.EnableSnapLayoutHitTest = true`）：悬停绿色缩放按钮时，`MacWindowRoot.HitTestWindowChrome` 返回 `MacHitTestResult.MaximizeButton`，由 `Win32Window` 在 `WM_NCHITTEST` 中映射为 **`HTMAXBUTTON`**，同时通过 `WM_NCMOUSEMOVE` / `WM_NCMOUSELEAVE` 同步三颗交通灯的悬停点亮状态，点击则经 `WM_NCLBUTTONUP` 切换最大化/还原。
  - 若悬停未弹出贴靠布局，请逐项核对：
    1. **系统版本与开关**：仅 **Windows 11** 支持，需确认「设置 → 系统 → 多任务处理 → 贴靠窗口 → 将鼠标悬停在窗口的最大化按钮上时显示贴靠布局」处于开启状态。
    2. **窗口状态限制**：当 `Resizable = false`、`CanMaximize = false`、未启用自定义无边框标题栏（`BorderlessCustomChrome = false`），或窗口正处于**全屏 / 最小化**状态时，命中测试会主动抑制 `HTMAXBUTTON`。
    3. **遮罩与标题栏遮挡**：若当前正显示模态遮罩（`MacAlertDialog` / `MacSheet`）、有未关闭的弹出层（`PopupLayer.HasOpenPopups`），或隐藏了标题栏 / 交通灯（`TitleBar.ShowTrafficLights = false`），绿灯不会触发贴靠浮层。
    4. **是否显式关闭了配置**：核查业务代码是否设置了 `root.EnableSnapLayoutHitTest = false`。
- **Q2：如何针对特定工具窗或自定义标题栏关闭 Windows 11 贴靠布局悬停？**
  - 将 `MacWindowRoot.EnableSnapLayoutHitTest` 设为 `false`，绿色缩放按钮即退回常规客户区按钮交互，不再向 Win32 返回 `HTMAXBUTTON`：
    ```csharp
    root.EnableSnapLayoutHitTest = false;
    ```

---

## 5. Linux X11 vs 原生 Wayland、XDG Desktop Portal 与 Zenity 4.0

### 5.1 系统运行依赖

在全新安装的 Linux 桌面或容器中运行 MacUI.Sharp 桌面应用前，建议确认以下运行库已就位：

#### Debian / Ubuntu
```bash
sudo apt-get update
sudo apt-get install -y \
    libx11-6 \
    libwayland-client0 \
    libwayland-egl1 \
    libfontconfig1 \
    libfreetype6 \
    libegl1 \
    libgl1 \
    libgles2 \
    libglib2.0-bin \
    xdg-desktop-portal \
    zenity \
    fonts-noto-core \
    fonts-noto-cjk
```

#### Fedora / RHEL / Rocky Linux
```bash
sudo dnf install -y \
    libX11 \
    wayland-libs-client \
    wayland-libs-egl \
    fontconfig \
    freetype \
    mesa-libEGL \
    mesa-libGL \
    glib2 \
    xdg-desktop-portal \
    zenity \
    google-noto-sans-cjk-fonts
```

#### Arch Linux
```bash
sudo pacman -S --needed \
    libx11 \
    wayland \
    fontconfig \
    freetype2 \
    mesa \
    glib2 \
    xdg-desktop-portal \
    zenity \
    noto-fonts \
    noto-fonts-cjk
```

### 5.2 X11 与原生 Wayland 对比与启用（`PreferWayland = true` / `--wayland`）

`MacUI.Sharp.Linux` 同时原生支持 **X11** 与 **原生 Wayland**：

| 维度 | X11（默认） | 原生 Wayland（可选显式开启） |
| :--- | :--- | :--- |
| **适用环境** | 所有 X11 桌面及开启了 XWayland 的 Wayland 会话（GNOME / KDE / Sway / Hyprland） | 现代 Wayland 会话（设置 `WAYLAND_DISPLAY` 且已安装 `libwayland-client.so.0`） |
| **渲染API 优先级** | `Egl` → `Glx` →（可选 `Vulkan`）→ `Software`（`XPutImage`） | `WaylandEgl`（`wl_egl_window`）→ `WaylandShm`（双缓冲 ARGB8888 `wl_shm`） |
| **原生协议支持** | 32 位 ARGB 透明、`_MOTIF_WM_HINTS`、EWMH、XIM 中文输入、XInput2 平滑滚动、Xdnd v5 双向拖放、XEmbed/SNI 托盘 | `wl_compositor`、`xdg_wm_base` / `xdg_toplevel` / `xdg_popup`、`wp_fractional_scale_v1`、`wp_viewporter`、`zxdg_exporter_v2`、`zwp_text_input_manager_v3`、`wl_seat`、高分屏 DPI 与 AT-SPI2 |
| **自动回退机制** | GPU 驱动命中黑名单自动切换 `XPutImage` 软件渲染API | 缺少 Wayland 会话或协议绑定失败时，只要存在 `DISPLAY` 即**自动无缝回退至 X11 / XWayland** |

**开启原生 Wayland 的方式**：

```csharp
using MacUI.Sharp.Desktop;

// 方式 A：通过链式构建器开启（推荐）
MacDesktopApp.Create()
    .UseTitle("Native Wayland App")
    .PreferWayland(true)
    .UseContent(root => BuildMainView(root))
    .Run();

// 方式 B：直接配置 MacPlatformOptions
var platformOptions = new MacPlatformOptions
{
    PreferWayland = true
};
```

在运行官方 Demo 时，也可以直接通过命令行参数 **`--wayland`** 启动原生 Wayland 模式：

```bash
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --wayland
```

> **纯 Wayland 无 XWayland 环境排错**：如果在没有设置 `DISPLAY`（未启用 XWayland）的纯 Wayland 环境中提示 `libwayland-client` 符号或 `xdg_wm_base` 不可用，请确认已安装 `libwayland-client0` / `libwayland-egl1`；若仅需在无头 CI 中测试 Wayland 离屏渲染路径，可设置环境变量 `MACUI_ALLOW_HEADLESS_WAYLAND=1` 并开启 `PreferWayland = true`。

### 5.3 原生文件框：XDG Desktop Portal 与 Zenity 4.0 兼容说明

`LinuxFileDialogProvider` 实现了分层探测机制（全程直接传参，不经过 shell 拼接，避免命令注入与特殊文件名转义问题）：

1. **首选 XDG Desktop Portal（`org.freedesktop.portal.FileChooser`）**：在 Flatpak / Snap 沙箱中，或只要会话总线上检测到 Portal 服务且存在 `gdbus`，就会优先调用桌面原生 Portal 文件选择器。它天然支持 Wayland、沙箱文件授权以及 GNOME / KDE 各自的原生文件框外观。
2. **自动回退 `zenity` 与 `kdialog`**：当 Portal 不可用（例如极简 WM 或未启动 Portal 守护进程）时，依次探测并调用 `zenity` 或 `kdialog`。
3. **Zenity 4.0 兼容性已内置处理**：**Zenity 4.0+**（Ubuntu 24.04+、Fedora 40+、Debian 13、Arch 等新发行版默认版本）移除了旧版保存框参数 `--confirm-overwrite`；如果程序硬编码该参数，保存文件框会直接报错退出。`LinuxFileDialogProvider` 启动后会自动探测并缓存 `zenity --version`：仅在 Zenity `3.x` 上附加 `--confirm-overwrite`，在 Zenity `4.0+` 上自动省略，保证保存对话框在所有新旧发行版稳定工作。

**文件对话框点不开时怎么查？**
- 在终端依次检查：
  ```bash
  which gdbus zenity kdialog
  zenity --version
  systemctl --user status xdg-desktop-portal
  ```
- 若处于精简桌面环境（如 i3 / Openbox / WSLg），确认已安装 `xdg-desktop-portal` + 对应后端（如 `xdg-desktop-portal-gtk` 或 `xdg-desktop-portal-kde`）及 `libglib2.0-bin`（含 `gdbus`），或者直接安装 `zenity` / `kdialog`。

### 5.4 Linux XIM 中文输入、高分屏缩放与无头容器运行

- **XIM 中文输入法（fcitx5 / IBus）**：`X11Window` 通过 `XOpenIM` + `XCreateIC` + `XFilterEvent` + `Xutf8LookupString`（支持 `XBufferOverflow` 动态扩容）完整提交 UTF-8 中文/CJK/Emoji。若切不出输入法，检查终端环境变量：`LC_CTYPE=zh_CN.UTF-8`、`XMODIFIERS=@im=fcitx`（或 `@im=ibus`），并确认已安装对应 XIM 前端守护服务。
- **Linux 高分屏文字偏小**：在 `~/.Xresources` 中设置 `Xft.dpi: 192`（2x 缩放）并执行 `xrdb -merge ~/.Xresources`，或在启动前设置 `GDK_SCALE=2` / `QT_SCALE_FACTOR=2`。
- **无头 CI / Docker 容器**：
  - `MacUI.Sharp.Tests` 全套单元测试使用 `RecordingCanvas`、`InMemoryClipboard` 与 `SkiaSurfaceHost.CreateSoftware`，**完全不需要 X11 / Wayland 显示服务器**，裸容器可直接跑 `dotnet test`。
  - Demo 的 `--screenshot` / `--screenshot-all` / `--screenshot-genie` 同样是纯软件离屏渲染，无需 `DISPLAY`。
  - 如需在无显示器 Linux 主机做真实 X11 窗口冒烟测试，可用：`xvfb-run -a dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --software`。

### 5.5 原生 Wayland 分数倍高分屏（`wp_fractional_scale_v1` + `wp_viewporter`）与 Portal 父窗（`zxdg_exporter_v2`）

- **Q1：在 Wayland 125% / 150% / 175% 分数倍缩放下界面发虚，如何确认已启用原生分数 HiDPI？**
  - 在原生 Wayland 模式下（`PreferWayland = true` 或 `--wayland`），`WaylandOutputManager` 与 `WaylandWindow` 会自动绑定合成器的 **`wp_fractional_scale_manager_v1`（`wp_fractional_scale_v1`）** 与 **`wp_viewporter`（`wp_viewport`）**：收到合成器的 120 分制 `preferred_scale`（如 `150%` = `180/120`）后，直接按精确物理像素渲染帧缓冲，将 `wl_surface::set_buffer_scale` 设为 `1` 并通过 `wp_viewport::set_destination` 声明逻辑尺寸，避免传统 2× 渲染再降采样造成的模糊，也防止非整除尺寸触发 `wl_surface::invalid_size` 协议错误。
  - **仍然发虚时的排查点**：
    1. **确认未回退到 XWayland**：默认模式优先走 X11/XWayland，受桌面 XWayland 缩放策略影响；请显式启用 `.PreferWayland(true)`（或运行 Demo 时加 `--wayland`）并确认环境中存在 `WAYLAND_DISPLAY`。
    2. **确认合成器广播了分数缩放协议**：若合成器未提供 `wp_fractional_scale_manager_v1` 或 `wp_viewporter`，`WaylandWindow` 会安全回退到整数 `wl_output` `buffer_scale`。在 GNOME 上可检查 `gsettings get org.gnome.mutter experimental-features` 是否包含 `scale-monitor-framebuffer`；KDE Plasma 6、Sway、Hyprland 默认支持双协议。
    3. **确认高 DPI 未被关闭**：保持 `MacPlatformOptions.EnablePerMonitorDpi = true`（默认值）。
- **Q2：原生 Wayland 下打开 XDG Desktop Portal 文件框时，为什么有时未居中附着在主窗口上？**
  - Wayland 不允许直接把窗口指针拼成 `x11:<hex>`；`WaylandWindow` 会在连接合成器后自动绑定 **`xdg-foreign-unstable-v2`（`zxdg_exporter_v2` / `zxdg_exported_v2`）** 导出匿名句柄，供 `LinuxFileDialogProvider.ResolvePortalParentWindow` 格式化为 **`wayland:<exported_handle>`** 作为 Portal 的 `parent_window`（可通过 `WaylandWindow.ExportedPortalHandle` 查看）。
  - 若文件框以独立顶层窗口弹出而未附着父窗，常见原因有二：
    1. **合成器未实现 `zxdg_exporter_v2`**：此时 `ExportedPortalHandle` 为 `null`，框架会**安全传入空字符串 `""`** 打开无父窗模态文件框，绝不会把 64 位 `wl_surface*` 误拼为非法 `x11:<hex>` 导致 Portal 拒绝请求；
    2. **调用时机或 Portal 后端问题**：确保调用文件框时主窗口已完成首次显示并传入对应 owner 句柄，且桌面已运行对应后端（`xdg-desktop-portal-kde` / `xdg-desktop-portal-gtk`）。

### 5.6 Linux X11 非拉丁键盘布局（俄语 / 阿拉伯语 / CJK）下的 `Ctrl+C` / `Ctrl+V` 快捷键排错

- **Q1：在 Linux X11 上切换到俄语（西里尔字母）、阿拉伯语、希腊语、希伯来语或 CJK 布局后，`Ctrl+C`、`Ctrl+V`、`Ctrl+X`、`Ctrl+Z`、`Ctrl+A` 会失效吗？**
  - **不会。** Series 0.7 引入了 **`X11KeyboardLayoutHelper.ResolveShortcutKey`**，当按住 `Control` 或 `Meta` 组合键时，严格按三级规则解析快捷键：
    1. **优先保留当前拉丁布局**：若激活布局返回的 keysym 已是 ASCII 拉丁字母或数字（`A-Z` / `0-9`），直接采用——完整保留 **QWERTY、AZERTY、QWERTZ、Dvorak、Colemak** 等键位；
    2. **回退 XKB Group-0 基准拉丁组**：当激活布局返回非拉丁字符（例如西里尔 `с` / `м` 或阿拉伯字母）时，自动通过 `XkbKeycodeToKeysym(display, keycode, group: 0, level: 0)` 查找基础拉丁组键值；
    3. **回退标准 Linux `evdev + 8` 物理键码**：即使系统仅配置了单一非拉丁键盘组（Group 0 本身也不是拉丁布局），仍会通过 `X11KeyboardLayoutHelper.MapHardwareKeycodeToLatinKeysym` 按硬件键码回退到标准 US QWERTY 拉丁键位，保障常用编辑快捷键始终可用。
- **Q2：若个别 X11 环境下非拉丁布局快捷键仍未响应，怎么排查？**
  - 执行 `setxkbmap -query` 检查 XKB 组配置（推荐将 `us` 置于 Group 0，如 `setxkbmap -layout us,ru`）；
  - 检查输入法（fcitx5 / IBus）自身快捷键设置，确认未被输入法前端先行拦截；
  - 自定义控件响应快捷键时请读取规范化后的 `MacKeyEventArgs.Key`，不要在按住 `Ctrl` 时去比对文本输入字符。

---

## 6. 虚拟机、远程桌面与老旧核显（`llvmpipe` / `SVGA3D`）自动恢复

### 现象说明

在 VMware、VirtualBox、QEMU/KVM、早期 WSL2 镜像或 Windows RDP 远程桌面中，OpenGL / EGL 经常由驱动层的软件模拟实现提供（如 Mesa `llvmpipe`、`softpipe`、VMware `SVGA3D` 或 Windows `Microsoft Basic Render Driver`）。这些驱动与 Skia GPU 渲染API 组合时，很容易引发**黑屏、高延迟、文字锯齿甚至闪退**。

> **运行时驱动重置与 RDP 重连**：除启动阶段驱动黑名单保护外，Windows 运行过程中发生的 GPU TDR 驱动重置或远程桌面重连均会触发自动重建与零拷贝 Software DIB 渲染API 兜底，详见 [4.4 节](#_4-4-windows-gpu-tdr-驱动重置与远程桌面重连自愈)。

### 内置驱动黑名单保护

默认情况下 `MacPlatformOptions.EnableDriverBlacklist = true`，`GpuDriverBlacklist` 会自动识别上述渲染器标识并安全跳过对应 GPU 后端，无缝切换至稳定的 CPU `Software` 渲染API。

### 追加自定义黑名单或临时关闭黑名单

```csharp
// 追加企业内网特定老旧显卡关键字
var options = new MacPlatformOptions
{
    EnableDriverBlacklist = true,
    AdditionalBlacklistedRenderers = new[] { "LegacyVirtualGL", "Intel(R) HD Graphics 2000" }
};

// 仅在排查驱动问题时临时关闭黑名单（生产环境不建议）
var debugOptions = new MacPlatformOptions
{
    EnableDriverBlacklist = false
};
```

---

## 7. 富格式剪贴板（`IRichClipboard`）与无头单元测试

- 所有内置文本控件（`MacTextField`、`MacSearchField`、`MacTextArea`、`MacCodeEditor`、`MacOtpInput`、`MacSelectableText`、`MacColorPicker`）均通过 **`MacWindowRoot.FindFor(this)?.Clipboard`** 读写剪贴板。
- **富格式支持（`IRichClipboard` + `MacDataObject`）**：`Win32Clipboard`、`X11Clipboard` 与无头测试默认的 `InMemoryClipboard` 均完整实现 **`IRichClipboard`**（继承自 `IMacClipboard`），在纯文本之外同时支持 **HTML、图像（`MacImageSource`）、文件列表** 以及自定义格式数据。
- **桌面运行自动接管**：调用 `root.AttachPlatformWindow(window)`（或通过 `MacDesktopApp.Create()` 启动）时，框架会自动将 `root.Clipboard` 绑定到系统原生剪贴板，与外部应用无缝复制粘贴。
- **无头测试隔离**：未绑定系统窗口时，`MacWindowRoot.Clipboard` 默认实例化线程安全的 **`InMemoryClipboard`**，不触碰宿主 OS 剪贴板，支持并行 CI 测试零干扰：
  ```csharp
  using MacUI.Sharp.Abstractions;
  using MacUI.Sharp.Core;

  var root = new MacWindowRoot { Clipboard = new InMemoryClipboard() };
  if (root.Clipboard is IRichClipboard rich)
  {
      rich.SetHtml("<b>Hello MacUI.Sharp</b>", plainTextFallback: "Hello MacUI.Sharp");
  }
  ```

更多 `IRichClipboard` 与 `MacDataObject` 实战用法请参见 [统一快捷封装指南](../usage/unified-helpers.md)。

---

## 8. 十万行 `MacDataGrid` 与 `MacVirtualListView` 虚拟化性能调优

`MacDataGrid`、`MacTreeView`、`MacTreeDataGrid` 与 `MacVirtualListView` 底层均使用 **`MacVirtualizingViewport.ComputeFixedHeightRange`** 计算可见切片，无论数据源有 1,000 行还是 1,000,000 行，每帧绘制复杂度均为 **O(visible)**（通常仅渲染 20–40 行）。若大数据集下仍觉掉帧或内存偏高，请逐项核对：

### 8.1 观测实际渲染行数

```csharp
// 即使数据源有 100,000 行，本帧实际绘制行数也应保持在视口可见数 + overscan（通常 < 45）
Console.WriteLine($"总行数: {grid.ViewItems.Count:N0}, 本帧实际绘制行数: {grid.LastRenderedRowCount}");
```

> **常见误区**：切勿将 `MacDataGrid` 或 `MacVirtualListView` 放入未限制高度的外层 `MacScrollViewer` 中！否则外层会以 `float.PositiveInfinity` 测量表格，导致虚拟化视口退化为全量高度。请直接将表格放进 `MacGrid`（`Star(1f)` 行）或 `MacDockPanel`（`LastChildFill = true`）中，使用其内置的高性能垂直滚动器。

### 8.2 高频渲染路径调优清单

| 调优点 | 推荐做法 | 避坑说明 |
| :--- | :--- | :--- |
| **`ValueSelector` 零重开销** | 直接返回缓存字段或简单 `ToString(CultureInfo.InvariantCulture)` | 避免在 `ValueSelector` 中做正则匹配、LINQ 聚合或数据库查询 |
| **批量注入数据** | 使用 `grid.SetItems(list)` 或 `MacObservableList<T>.AddRange(...)` / `Reset(...)` | 避免在循环里 10 万次逐行 `Add` 触发 10 万次视图重算 |
| **过滤与排序防抖** | 搜索框输入配合 `MacDispatcher.Debounce("grid-filter", 200, ...)` 再调用 `grid.SetFilter(keyword)` | 防止每敲一个字母就立刻全表扫描 10 万行 |
| **`SummarySelector` 汇总行** | 10 万行以上预先缓存统计值，在 `SummarySelector` 中直接格式化返回 | `ShowSummaryRow = true` 时避免每帧重绘都全表汇总 |
| **百万条纯日志流** | 优先使用 `MacVirtualListView`（`ItemCount` + `TextProvider` 委托） | 无需提前实例化 100 万个对象包装行，保持 O(1) 内存占用 |
| **列表大量缩略图** | 复用同一 `MacImageSource` 实例，按需管理 `SkiaImageCache` | 避免在渲染回调里反复调用 `MacImageSource.FromBytes(...)` 导致 `CacheId` 变动击穿 LRU 缓存 |

---

## 9. `MacPopupLayer` Z-Order 层级、跨窗独立 OS 浮层与轻关闭排错

### 9.1 窗口层级结构（从底到顶）

在 `MacWindowRoot` 内部，视觉渲染与命中测试按以下层级协作（`V0.5-RC3` 已将全局 `FeedbackOverlay` 提升至顶层，确保在遮罩与页面过渡之上始终可见）：

```mermaid
flowchart BT
    Base["1. 主内容层 (TitleBar / Sidebar / Content)"] --> Overlay["2. 窗口级模态遮罩 (_activeOverlay)<br/>MacAlertDialog / MacSheet / MacImagePreview"]
    Overlay --> Popup["3. MacPopupLayer (窗内顶层 Z-Order 堆栈 & 跨窗 IOsPopupWindow)<br/>MacMenuBar 下拉 / MacContextMenu / MacPopover / MacCommandPalette / 各选择器下拉"]
    Popup --> Feedback["4. FeedbackOverlay (顶层全局反馈层)<br/>MacToastManager / MacNotificationCenter（空白区透明穿透）"]
```

### 9.2 常见问题与排查

- **Q1：调用了 `popover.Open(button)` 或 `contextMenu.ShowFor(control, pt)`，但浮层完全没显示？**
  - **原因**：`ShowFor` / `Open(anchor)` 内部通过 `MacWindowRoot.FindFor(control)` 查找所属窗口的 `PopupLayer`。如果控件尚未挂入 `MacWindowRoot` 视觉树（或尚未经过首次 `Arrange`，导致 `anchor.Bounds` 为 `0`），就无法自动定位。
  - **解决**：确保控件已挂入视觉树并完成布局后再打开，或显式传入 `root.PopupLayer`（如 `contextMenu.Show(root.PopupLayer, point)`、`palette.Open(root.PopupLayer)`）。

- **Q2：小窗口边缘的右键菜单或下拉框会被窗口边界裁切吗？**
  - **不会**。除 `PopupPositioner.CalculateBounds` 内置的主轴自动翻转与 `ViewportMargin` 钳制外，在支持 `IOsPopupHostCapability` 的桌面平台上（Windows Win32 与 Linux X11），框架还支持通过 **`IOsPopupWindow`** 创建独立 OS 顶层浮层弹窗，让菜单、下拉列表与提示框自然跨越主窗口边界显示。

- **Q3：窗口缩放（Resize）后独立 `MacPopupLayer` 位置偏移了怎么办？**
  - 如果你自行维护了非 `MacWindowRoot.PopupLayer` 的独立 `MacPopupLayer`，请在容器 `Arrange` 或窗口 `Resized` 后调用 `popupLayer.RepositionAll()` 重新计算钳制坐标。

- **Q4：点击浮层外部或按 `Escape` 未关闭弹窗？**
  - 检查打开浮层时是否把 `lightDismiss` 或 `closeOnEscape` 设为了 `false`。
  - `MacAlertDialog` 默认禁止点击暗色遮罩误关（必须点击动作按钮），而 `MacSheet` 与 `MacDrawer`（`CloseOnBackdropClick = true`）支持点击外部关闭。
  - `MacToastManager` 与 `MacNotificationCenter` 气泡外的空白区域命中测试已做**透明穿透**，不会遮挡下层按钮点击。

---

## 10. 字体与中日韩（CJK）文本回退、HarfBuzz 排版说明

macOS 默认使用 **SF Pro Display / SF Pro Text / SF Mono** 与 **PingFang SC**；在 Windows 与 Linux 上通常未预装。`MacUI.Sharp.Skia.SkiaTypefaceCache` 内置多级跨平台回退链并按字重（`UltraLight` 到 `Black`）缓存，同时搭配 `SkiaHarfBuzzTextShaper` 处理复杂文字塑形（RTL、Emoji ZWJ 复合表情与编程连字）：

- **西文与系统 UI 字体回退顺序**：
  - Windows：`SF Pro Text` / `SF Pro Display` → `Segoe UI Variable` / `Segoe UI` → `Arial` → 系统默认字体
  - Linux：`SF Pro Text` → `Inter` / `Noto Sans` / `Ubuntu` / `DejaVu Sans` → FontConfig 默认匹配
- **等宽字体回退顺序**：`SF Mono` → `Cascadia Mono` / `Consolas` / `JetBrains Mono` / `DejaVu Sans Mono`
- **中文 / 日文 / 韩文字符回退**：当首选西文字体不包含某个 Unicode 码位时，`SkiaTypefaceCache` 通过 `SKFontManager.Default.MatchCharacter(...)` 自动查找包含该字符的系统字体（Windows 自动命中 `Microsoft YaHei UI` / `Segoe UI Symbol`，Linux 自动命中 `Noto Sans CJK SC` / `WenQuanYi Micro Hei`），并针对 Emoji 与 CJK 做独立分流缓存，防止 Emoji 字体污染中文字体池。

### Linux 中文显示为“豆腐块”（口口口）怎么办？

说明容器或精简系统缺少 CJK 字体包。安装 `fonts-noto-cjk`（Ubuntu/Debian）、`google-noto-sans-cjk-fonts`（Fedora）或 `noto-fonts-cjk`（Arch）后，执行 `fc-cache -fv` 刷新缓存即可恢复正常。

---

## 11. 构建与 xUnit v3 测试常见问题

### Q1：运行 `dotnet test` 时提示运行器异常或找不到测试？

MacUI.Sharp 采用 **xUnit v3 + Microsoft Testing Platform (`xunit.v3.mtp-v1`)**，仓库根 `global.json` 已声明 `"runner": "Microsoft.Testing.Platform"`。请在仓库根目录执行：

```bash
# 运行全部 5 个目标框架（net48;net8.0;net9.0;net10.0;net11.0）
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj

# 仅运行单个目标框架
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net9.0
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net48
```

### Q2：本机未安装 .NET 11 预览版 SDK 时如何编译或测试？

`Directory.Build.props` 默认覆盖 `net48;net8.0;net9.0;net10.0;net11.0` 五目标构建。若本机仅安装了部分 SDK（如 .NET 8 / 9 / 10），可通过 `-f` 指定单个目标框架，或在命令行覆盖 `MacUITargetFrameworks`：

```bash
dotnet build MacUI.Sharp.sln -p:MacUITargetFrameworks="net48;net8.0;net9.0;net10.0"
```

### Q3：为什么 `MacUI.Sharp.Tests` 没有 `Program.cs` 却设置了 `<OutputType>Exe</OutputType>`？

这是 `xunit.v3.mtp-v1` 的标准机制：xUnit v3 会在编译期自动生成测试进程入口点。**切勿**在测试项目中手动添加 `Program.cs`，否则会产生重复入口点错误（`CS0017`）。

---

## 12. 实验性功能：macOS 神奇最小化 / 恢复效果（Genie Effect）常见问题

### Q1：为什么点击最小化按钮没有看到神奇 S 曲线效果？

神奇最小化/恢复属于**显式开启的实验性功能**，默认值为 `MacWindowMinimizeEffect.None`。可通过以下任一方式启用：

- **启动配置**：通过 `MacDesktopApp.Create().UseMinimizeEffect(MacWindowMinimizeEffect.Genie, durationMs: 360)` 或在 `MacWindowOptions.TransitionOptions` 中设置 `MinimizeEffect = MacWindowMinimizeEffect.Genie`（或 `Scale`）；
- **运行时切换**：调用 `MacConfig.SetMinimizeEffect(MacWindowMinimizeEffect.Genie, 360)` 或直接设置 `window.MinimizeEffect = MacWindowMinimizeEffect.Genie;`；
- **官方 Demo**：通过 `--genie` 启动，或在「进阶控件与实验功能 (Pro & Experimental)」页打开开关并点击预览（`window.PlayMinimizeEffectPreview()`）。

### Q2：为什么在无合成器 Linux X11 或基础远程桌面中没有播放透明变形？

- **Linux X11**：`X11GenieAnimator` 需要 32 位 ARGB TrueColor 视觉与运行中的 X11 合成器（如 Mutter、KWin、Picom）。缺少 32 位 ARGB 视觉（例如极简 WM 或默认 24 位 Xvfb）时，框架会自动安全降级为标准 `XIconifyWindow`，避免黑底闪烁。
- **Windows**：在低配核显或高分辨率 4K 屏幕上，若希望进一步提升动画流畅度，可将 `MacWindowTransitionOptions.MeshColumns` / `MeshRows` 调为 `18 × 24`（默认 `24 × 32`），并将 `DurationMs` 控制在 `320–400` ms 左右。

---

## 13. 自定义 `MacLocalization` 多语言字典与实时热切换

### Q1：如何在启动时设为默认中文，或覆盖个别内置文案？

`MacLocalization.Current` 默认为 `"en-US"`（使用 `MacDesktopApp.Create().UseLanguage(MacLocalization.ChineseSimplified)` 或在构造窗口树前设置 `CurrentLanguage` 即可全量切换内置控件文案）：

```csharp
using MacUI.Sharp.Localization;

MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified; // "zh-CN"

// 覆写单个内置键（例如把警示框“好”改为“确定”）
MacLocalization.Current.SetTranslation("zh-CN", "common.ok", "确定");
```

### Q2：运行时调用 `MacConfig.ToggleLanguage()` 后，自己创建的 `MacLabel` 为什么没变？

内置控件的默认提示词会在绘制时动态查询 `MacLocalization.Current`，但业务代码构造时直接传入的静态字符串（如 `new MacLabel("固定文本")`）不会自动回写。请订阅 `MacConfig.LanguageChanged`（或 `MacLocalization.Current.LanguageChanged`）事件刷新对应文本或重建当前视图，并在回调末尾调用 `windowRoot.InvalidateMeasure()`。

### Q3：新增第三方语言（如 `ja-JP` / `de-DE`）时，漏翻词条会报错吗？

不会。`MacLocalization.Get(key, fallback)` 严格按照 **`CurrentLanguage -> en-US -> fallback -> key`** 回退链查找，永远不会抛出 `KeyNotFoundException`。

---

## 14. 按需渲染节能（`RenderOnDemand`）与自定义控件动画唤醒

### Q1：为什么启用 `RenderOnDemand = true` 后应用静止时 CPU 几乎为 0%？

`MacPlatformOptions.RenderOnDemand`（默认 `true`）会让 Win32 / Linux 宿主在每帧结束前检查 `MacWindowRoot.HasPendingRender` 与 `GetNextAnimationWakeDelaySeconds()`。只要没有脏区失效、没有全局 `AnimationClock` 动画且没有可见子控件的 `HasActiveAnimation == true`，宿主即停止无效重绘，转为系统级事件阻塞休眠（Windows `MsgWaitForMultipleObjects` / Linux 事件描述符等待）。

### Q2：自定义控件在 `OnAnimationTick` 中更新弹簧，为什么在 `RenderOnDemand = true` 下只动了一帧就停了？

请确认自定义 `MacElement` 覆写了 **`HasActiveAnimation`** 属性：

```csharp
public override bool HasActiveAnimation => !_mySpring.IsSettled;
```

只有当 `HasActiveAnimation` 返回 `true`（或持续调用 `InvalidateVisual()`）时，宿主消息循环才会继续按当前帧率策略派发下一帧 `OnAnimationTick`；弹簧收敛后返回 `false`，窗口随即恢复 0 FPS 休眠。若需满帧率基准测试，可在 `MacPlatformOptions` 中设置 `RenderOnDemand = false` 或开启 `MacConfig.UnlockFrameRate = true`。更多性能调优详见 [性能模式、帧率解锁与渲染优化](../usage/performance-and-frame-rate.md)。

---

## 15. 双向滚动（`MacScrollViewer`）与独立水平 `MacScrollBar` 常见误区

- **Q1：为什么放进 `MacScrollViewer` 的超宽内容没有出现底部水平滚动条？**
  - `MacScrollViewer.HorizontalScrollEnabled` 默认为 `false`（常规文档与设置页仅纵向滚动并自动换行）。需要左右平移画布、宽表格或长代码时请显式开启：
    ```csharp
    var scroller = new MacScrollViewer
    {
        HorizontalScrollEnabled = true,
        VerticalScrollEnabled = true,
        SmoothScrolling = true,
        ShowHorizontalScrollBar = true
    };
    ```
- **Q2：普通单轴鼠标滚轮如何横向滚动？**
  - 按住 **`Shift` 键 + 上下滚动鼠标滚轮**，当 `HorizontalScrollEnabled = true` 时，`MacScrollViewer` 会自动将垂直滚轮增量映射为水平滚动；触摸板双指左右滑动原生响应 `DeltaX`。
- **Q3：滚动长表单时会有频繁重新布局卡顿吗？**
  - 自 `V0.5-RC3` 起，`MacScrollViewer` 已采用零重排（Zero-Arrange）画布平移顺滑滚动与视口外脏矩形精确裁剪，滚动期间不触发子树反复测量与排列；同时可通过 `scroller.ScrollIntoView(targetElement)` 自动将目标元素滚入可视区。
- **Q4：为什么单元测试中派发滚轮事件后 `ScrollOffsetY` 没有立刻等于目标值？**
  - 当 `SmoothScrolling = true` 且元素挂在 `MacWindowRoot` 视觉树中时，滚轮会更新目标偏移并通过 `OnAnimationTick(dt)` 平滑逼近。如需立即跳转，请调用 `scroller.ScrollTo(x, y)`，或在测试中设置 `scroller.SmoothScrolling = false` / 推进 `root.StepAnimations(...)`。
- **Q5：切勿将自带虚拟滚动的控件放进无界高度 `MacScrollViewer` 中！**
  - `MacDataGrid`、`MacVirtualListView`、`MacTreeView`、`MacCodeEditor` 与 `MacColumnView` 均内置虚拟化与滚动器，请直接放入有界高度容器（如 `MacGrid` 的 `Star(1f)` 行或 `MacSplitView` 窗格）。

---

## 16. Linux 系统托盘可见性与 KDE Plasma 深浅色主题同步排错

### 16.1 Linux 系统托盘图标不显示排查（D-Bus `StatusNotifierWatcher` / GNOME AppIndicator vs XEmbed 与 `IsSupported`）

- **Q1：为什么在部分 Linux 桌面（尤其是原版 GNOME）上看不到 `MacTrayIcon` 托盘图标，或者 `IsSupported` 返回 `false`？**
  - `LinuxTrayIcon` 按「现代 D-Bus SNI → 传统 X11 XEmbed」分层探测，并**如实返回 `LinuxTrayIcon.IsSupported`**（对应高阶封装 **`MacTrayIcon.IsNativeSupported`**），绝不在缺少宿主的会话里假报成功：
    1. **首选 D-Bus SNI（`LinuxTrayBackendKind.StatusNotifierItem`）**：通过 `libdbus-1.so.3` 检查会话总线是否存在 **`org.kde.StatusNotifierWatcher`** 宿主，并暴露 `org.kde.StatusNotifierItem` 与 `com.canonical.dbusmenu` 菜单（同时支持原生 Wayland 与 X11，开箱适配 **KDE Plasma、Waybar、XFCE、LXQt** 以及启用了 AppIndicator 扩展的 **GNOME**），同时监听 `NameOwnerChanged` 信号，桌面面板重启后可自动重新注册。
    2. **自动回退 X11 XEmbed（`LinuxTrayBackendKind.XEmbed`）**：当会话总线没有 `StatusNotifierWatcher` 且处于 X11 会话时，探测 `_NET_SYSTEM_TRAY_S{n}` 托盘管理器，使用 Skia + `XPutImage` 停靠图标与右键菜单。
    3. **无宿主时诚实返回 `false`**：在未安装托盘扩展的原版 GNOME Shell、无状态栏平铺 WM 或无头 CI 环境下，`LinuxTrayIcon.IsSupported`（以及 `MacTrayIcon.IsNativeSupported`）返回 `false` 且 `ActiveBackend == LinuxTrayBackendKind.None`。
  - **排查与修复步骤**：
    - **原版 GNOME 桌面**：GNOME Shell 默认不提供系统托盘宿主，需安装并启用 **AppIndicator and KStatusNotifierItem Support** 扩展（Debian / Ubuntu / Fedora 均可安装 `gnome-shell-extension-appindicator`，启用后重新登录会话）。
    - **确认 `libdbus-1` 与 `StatusNotifierWatcher` 宿主状态**：
      ```bash
      # 返回 boolean true 表示当前桌面已提供 D-Bus SNI 托盘宿主
      dbus-send --session --dest=org.freedesktop.DBus --type=method_call --print-reply \
        /org/freedesktop/DBus org.freedesktop.DBus.NameHasOwner string:org.kde.StatusNotifierWatcher
      ```
      同时确认系统已安装 `libdbus-1-3`（Debian / Ubuntu）、`dbus-libs`（Fedora）或 `dbus`（Arch）。
    - **“关闭窗口最小化到托盘”防呆写法**：在拦截关闭事件隐藏主窗口前，务必先检查托盘可用性，防止无托盘宿主时主窗口彻底消失：
      ```csharp
      if (trayIcon.IsNativeSupported && trayIcon.IsVisible)
      {
          // 安全隐藏到系统托盘
      }
      else
      {
          // 当前桌面无托盘宿主：改为普通最小化或正常退出
      }
      ```

### 16.2 KDE Plasma 深浅色主题未跟随系统切换排查（`~/.config/kdeglobals` 与 XDG Portal `SettingChanged`）

- **Q1：在 KDE Plasma 上切换系统浅色 / 深色主题时，应用为什么没有自动变色，或延迟了约 2–3 秒才切换？**
  - `LinuxSystemThemeProvider` 按以下 4 级顺序识别系统外观，并由进程级共享监听器派发变化：
    1. **XDG Desktop Portal（首选实时路径）**：读取 `org.freedesktop.portal.Settings` 的 `org.freedesktop.appearance` / `color-scheme`（`uint32 1` = 深色、`uint32 2` = 浅色），并通过 **`dbus-monitor`** 订阅 **`SettingChanged`** 信号实现即时推送。
    2. **GNOME / GTK `gsettings`**：回退读取 `org.gnome.desktop.interface` 的 `color-scheme` 与 `gtk-theme`。
    3. **KDE Plasma `kdeglobals` 文件解析**：按 `$XDG_CONFIG_HOME/kdeglobals`（默认 **`~/.config/kdeglobals`**）解析并按文件修改时间缓存，优先读取 **`[Colors:Window]` 的 `BackgroundNormal`**（按 Rec.709 亮度 `< 128` 判定为深色），若未配置 RGB 则回退解析 **`[General]` 的 `ColorScheme`** 中的 `dark` / `light` 关键字。
    4. **`GTK_THEME` 环境变量**：检查 `:dark` / `:light` 后缀，均无法判定时默认返回浅色。
  - **常见排查清单**：
    1. **先确认应用已开启跟随系统主题**：`MacConfig.FollowSystemTheme` 默认值为 **`false`**。请在启动链中显式调用 `.FollowSystemTheme(true)`，或运行时设置 `MacConfig.FollowSystemTheme = true`。
    2. **切换有约 2.5 秒延迟而非瞬间生效**：说明系统缺少 `dbus-monitor` 或 `xdg-desktop-portal-kde` 未发出 `SettingChanged` 信号，框架已自动退回到 **2.5 秒轮询** 检测 `~/.config/kdeglobals`。安装 `dbus` 与 `xdg-desktop-portal-kde` 即可恢复实时推送：
       ```bash
       # 手动查看 Portal 返回的 color-scheme（uint32 1=深色, 2=浅色, 0=无偏好）
       dbus-send --session --print-reply --dest=org.freedesktop.portal.Desktop \
         /org/freedesktop/portal/desktop org.freedesktop.portal.Settings.Read \
         string:org.freedesktop.appearance string:color-scheme
       ```
    3. **检测结果与 KDE 配色不一致**：检查 `~/.config/kdeglobals`（若设置了 `XDG_CONFIG_HOME` 则检查 `$XDG_CONFIG_HOME/kdeglobals`）中 `[Colors:Window]` 的 `BackgroundNormal=R,G,B` 与 `[General]` 的 `ColorScheme=`；同时确认环境中没有残留强制覆盖的 `GTK_THEME` 变量（例如 `GTK_THEME=Adwaita:dark`）。

---

## 相关文档

- [快速上手指南](../usage/getting-started.md)
- [统一快捷封装指南](../usage/unified-helpers.md)
- [性能模式、帧率解锁与渲染优化](../usage/performance-and-frame-rate.md)
- [平台能力、引擎升级与项目脚手架](../usage/v02-platform-and-dx.md)
- [核心架构与渲染API](../development/architecture.md)
- [Win32 & Linux (X11/Wayland) 平台后端](../development/platform-backends.md)
