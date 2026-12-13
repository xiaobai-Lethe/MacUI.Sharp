# 常见问题与排错手册 (FAQ & Troubleshooting)

本文整理了使用 **MacUI.Sharp（V0.1-RC）** 时的常见问题与排查方法，涵盖 `.NET Framework 4.8` 部署、NuGet 打包、大列表虚拟化调优、弹出层定位、剪贴板与中文 IME 输入、GPU 后端诊断、高分屏缩放、实验性 Genie 最小化效果、多语言切换、按需渲染以及双向滚动。

---

## 目录

1. [`.NET Framework 4.8` 部署与编译检查清单](#_1-net-framework-4-8-部署与编译检查清单)
2. [NuGet 打包、符号包与多框架分发指南](#_2-nuget-打包、符号包与多框架分发指南)
3. [十万行 `MacDataGrid` 与 `MacVirtualListView` 虚拟化性能调优](#_3-十万行-macdatagrid-与-macvirtuallistview-虚拟化性能调优)
4. [`MacPopupLayer` Z-Order 层级、视口翻转与轻关闭排错](#_4-macpopuplayer-z-order-层级、视口翻转与轻关闭排错)
5. [原生剪贴板（`Win32Clipboard` / `X11Clipboard`）、中文 IME 输入与无头测试](#_5-原生剪贴板-win32clipboard-x11clipboard-、中文-ime-输入与无头测试)
6. [GPU 后端诊断、强制软件渲染与 Demo CLI 参数](#_6-gpu-后端诊断、强制软件渲染与-demo-cli-参数)
7. [虚拟机、远程桌面与老旧核显（`llvmpipe` / `SVGA3D`）自动恢复](#_7-虚拟机、远程桌面与老旧核显-llvmpipe-svga3d-自动恢复)
8. [Linux X11 系统运行依赖、Wayland 与无头容器检查](#_8-linux-x11-系统运行依赖、wayland-与无头容器检查)
9. [高分屏（HiDPI / 4K / 多屏混搭）清晰度排查](#_9-高分屏-hidpi-4k-多屏混搭-清晰度排查)
10. [字体与中日韩（CJK）文本回退说明](#_10-字体与中日韩-cjk-文本回退说明)
11. [构建与 xUnit v3 测试常见问题](#_11-构建与-xunit-v3-测试常见问题)
12. [实验性功能：macOS 神奇最小化 / 恢复效果（Genie Effect）常见问题](#_12-实验性功能-macos-神奇最小化-恢复效果-genie-effect-常见问题)
13. [自定义 `MacLocalization` 多语言字典与实时热切换](#_13-自定义-maclocalization-多语言字典与实时热切换)
14. [按需渲染节能（`RenderOnDemand`）与自定义控件动画唤醒](#_14-按需渲染节能-renderondemand-与自定义控件动画唤醒)
15. [双向滚动（`MacScrollViewer`）与独立水平 `MacScrollBar` 常见误区](#_15-双向滚动-macscrollviewer-与独立水平-macscrollbar-常见误区)

---

## 1. `.NET Framework 4.8` 部署与编译检查清单

MacUI.Sharp 直接支持 `net48` 目标，让现有 `.NET Framework 4.8` 项目也能直接使用，无需迁移运行时。发布前建议核对以下事项：

### 1.1 编译期检查（开发机与 CI）

- **无需本地安装 .NET 4.8 Developer Pack**：仓库根 `Directory.Build.props` 已针对 `net48` 自动引用 `Microsoft.NETFramework.ReferenceAssemblies.net48`（`PrivateAssets="all"`），因此可在 Windows 10/11 或 Linux CI 服务器上直接执行：
  ```bash
  dotnet build MacUI.Sharp.sln -f net48 -c Release
  ```
- **避免调用仅在 .NET Core / .NET 5+ 提供的 API**：业务代码若同样编译面向 `net48`，请遵循以下兼容写法：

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

### 1.2 运行期部署核对表（目标客户机）

| 检查项 | 预期文件 / 配置 | 缺失时的现象与处理 |
| :--- | :--- | :--- |
| **Skia 原生渲染库** | 输出根目录或 `runtimes/win-x64/native/`（或 `x86`）存在 **`libSkiaSharp.dll`**（由 `SkiaSharp.NativeAssets.Win32` 提供） | 缺失会抛出 `DllNotFoundException: libSkiaSharp`；请确认项目直接或间接引用 `MacUI.Sharp.Skia` 且未手动过滤 native 资产 |
| **ANGLE D3D11 原生库** | 输出目录或 `runtimes/win-x64/native/` 存在 **`av_libGLESv2.dll`**（由 `Avalonia.Angle.Windows.Natives` 提供，`Win32AngleEglPresenter` 会自动探测 `runtimes/win-{arch}/native/av_libglesv2.dll`） | 缺失**不会崩溃**，会自动降级至原生 WGL 或 GDI DIBSection 软件渲染；建议完整随行拷贝以获得最佳 D3D11 硬件加速帧率 |
| **明确进程位数（禁止 32/64 错配）** | 可执行项目 `.csproj` 显式配置 `<PlatformTarget>x64</PlatformTarget>` 或 `<Prefer32Bit>false</Prefer32Bit>` | 若 `net48` 默认以 `AnyCPU + Prefer32Bit=true` 启动为 32 位进程，加载 `x64\libSkiaSharp.dll` 时会触发 `BadImageFormatException` |
| **高 DPI 清单** | 保持 `MacPlatformOptions.EnablePerMonitorDpi = true`，企业嵌套宿主推荐在 `app.manifest` 声明 `PerMonitorV2` | 避免部分 Windows 组策略下首次窗口创建尺寸被系统虚拟化缩放 |
| **发布命令校验** | 执行 `dotnet publish -f net48 -c Release -o ./publish-net48` 并核查输出目录内的原生 DLL 与 `.exe.config` | 确认打包进安装器（MSI / Inno Setup / ZIP）时未遗漏 `runtimes/` 子目录 |

---

## 2. NuGet 打包、符号包与多框架分发指南

MacUI.Sharp（当前预发布版本 **`0.1.0-rc.1` / `V0.1-RC`**）拆分为 4 个独立 NuGet 包（配置位于根目录 `Directory.Build.props` 及各 `src/*/*.csproj`），每个包均包含 `.NET Framework 4.8` 及 `.NET 8–11`（`net48;net8.0;net9.0;net10.0;net11.0`）程序集、XML 文档、`README.md`、`LICENSE` 及 `.snupkg` 调试符号包：

| NuGet 包 | 依赖关系 | 原生依赖传递 |
| :--- | :--- | :--- |
| `MacUI.Sharp` | 零第三方依赖 | 无（纯托管） |
| `MacUI.Sharp.Skia` | `MacUI.Sharp` | 自动传递 `SkiaSharp`、`SkiaSharp.NativeAssets.Win32`、`SkiaSharp.NativeAssets.Linux` |
| `MacUI.Sharp.Win32` | `MacUI.Sharp`, `MacUI.Sharp.Skia` | 自动传递 `Avalonia.Angle.Windows.Natives` |
| `MacUI.Sharp.Linux` | `MacUI.Sharp`, `MacUI.Sharp.Skia` | 使用系统 `libX11` / `libEGL` / `libGL` |

### 2.1 本地构建与验证 NuGet 包

```bash
# 打包全部 4 个 Release NuGet 包与 .snupkg 调试符号包
dotnet pack MacUI.Sharp.sln -c Release -o ./artifacts/nupkg

# 若本机未安装 .NET 11 预览版 SDK，可临时裁剪打包目标框架集合
dotnet pack MacUI.Sharp.sln -c Release -o ./artifacts/nupkg -p:MacUITargetFrameworks="net48;net8.0;net9.0;net10.0"
```

### 2.2 NuGet 打包常见排查

- **问题：离线环境或私有源安装后 `net48` 项目未复制 `libSkiaSharp.dll`？**
  - 检查消费端 `.NET Framework 4.8` 项目是否仍在使用老旧的 `packages.config`。请迁移为 `<PackageReference>` 或 SDK-style `.csproj`，MSBuild 才会正确展开 `runtimes/win-x64/native/` 资产。
- **问题：仅开发 Windows 应用需要安装 `MacUI.Sharp.Linux` 吗？**
  - 不需要。只引用 `MacUI.Sharp` + `MacUI.Sharp.Skia` + `MacUI.Sharp.Win32` 即可；跨平台发布时再同时引用 `MacUI.Sharp.Linux`。
- **问题：验证 `.nupkg` 内部是否包含全部 5 个 TFM 与 `README.md`？**
  - `.nupkg` 本质是标准 ZIP 压缩包，可在 PowerShell 中检查目录结构：
    ```powershell
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::OpenRead(".\artifacts\nupkg\MacUI.Sharp.0.1.0-rc.1.nupkg").Entries.FullName
    ```

---

## 3. 十万行 `MacDataGrid` 与 `MacVirtualListView` 虚拟化性能调优

`MacDataGrid`、`MacTreeView`、`MacTreeDataGrid` 与 `MacVirtualListView` 均底层采用 **`MacVirtualizingViewport.ComputeFixedHeightRange`** 计算可见切片，理论上无论载入 1,000 行还是 1,000,000 行，每帧绘制复杂度均为 **O(visible)**（通常仅渲染 20–40 行）。如果在大数据集下仍然感到掉帧或内存偏高，请按以下要点逐项排查：

### 3.1 观测实际渲染行数

```csharp
// 验证虚拟化是否正常工作：即使数据源有 100,000 行，每帧渲染行数也应保持在视口可见数 + overscan（通常 < 45）
Console.WriteLine($"总行数: {grid.ViewItems.Count:N0}, 本帧实际绘制行数: {grid.LastRenderedRowCount}");
```

> **常见误区**：切勿将 `MacDataGrid` 或 `MacVirtualListView` 放入外层 `MacScrollViewer` 中且不给固定/有界高度！否则外层 `MacScrollViewer` 会以无限高度（`float.PositiveInfinity`）测量表格，导致虚拟化视口退化为全量高度。请直接将 `MacDataGrid` 放入 `MacGrid`（`Star(1f)` 行）或 `MacDockPanel`（`LastChildFill = true`）中，使用其内置的高性能垂直滚动器。

### 3.2 高频渲染路径调优清单

| 调优点 | 推荐做法 | 避坑说明 |
| :--- | :--- | :--- |
| **`ValueSelector` 零重开销** | 直接返回缓存字段或简单 `ToString(CultureInfo.InvariantCulture)` | 避免在 `ValueSelector` 中执行正则匹配、LINQ 聚合或数据库懒加载 |
| **批量注入数据** | 使用 `grid.SetItems(list)` 或 `MacObservableList<T>.AddRange(...)` / `Reset(...)` | 避免在 `for` 循环中 100,000 次逐行 `Add` 触发 10 万次视图重算 |
| **过滤与排序** | 在用户输入搜索框时做 150–250ms 防抖后再调用 `grid.SetFilter(keyword)` | 防止用户每敲一个字母就在 10 万行上立刻全表扫描 |
| **`SummarySelector` 汇总行** | 10 万行以上场景可将汇总值预计算并缓存，在 `SummarySelector` 中直接返回格式化结果 | `ShowSummaryRow = true` 时避免每次重绘做昂贵反射统计 |
| **纯日志/百万条流水场景** | 优先使用 `MacVirtualListView`（仅配置 `ItemCount` + `TextProvider` 委托） | 无需提前实例化 100 万个 `object` 包装行，实现真正 O(1) 内存占用 |
| **列表含大量缩略图** | 通过 `MacImageSource` 复用同一实例，并按需调整 `SkiaImageCache` 容量或调用 `SkiaImageCache.Shared.Remove(id)` | 避免在渲染委托里反复调用 `MacImageSource.FromBytes(...)` 导致 `CacheId` 不断变化击穿 LRU 缓存 |

---

## 4. `MacPopupLayer` Z-Order 层级、视口翻转与轻关闭排错

### 4.1 窗口层级结构（从底到顶）

在 `MacWindowRoot` 内部，视觉渲染与命中测试按以下层级有序协作：

```mermaid
flowchart BT
    Base["1. 主内容层 (TitleBar / Sidebar / Content)"] --> Overlay["2. 窗口级模态遮罩 (_activeOverlay)<br/>MacAlertDialog / MacSheet / MacImagePreview"]
    Overlay --> Popup["3. MacPopupLayer (最顶层 Z-Order 堆栈)<br/>MacMenuBar 下拉 / MacContextMenu / MacPopover / MacCommandPalette / 各选择器下拉"]
```

### 4.2 常见问题与排查

- **Q1：调用了 `popover.Open(button)` 或 `contextMenu.ShowFor(control, pt)`，但浮层完全没有显示？**
  - **原因**：`ShowFor` / `Open(anchor)` 内部通过 `MacWindowRoot.FindFor(control)` 向上追溯所属窗口的 `PopupLayer`。如果控件尚未添加到 `MacWindowRoot` 视觉树中（或尚未执行过首次 `Arrange`，导致 `anchor.Bounds` 宽高为 `0`），就无法自动定位。
  - **解决**：确保在控件挂入 `MacWindowRoot` 且布局完成后打开，或显式传入 `root.PopupLayer`（例如 `contextMenu.Show(root.PopupLayer, point)`、`palette.Open(root.PopupLayer)`）。

- **Q2：下拉菜单靠近窗口底部或右边缘时会被裁切吗？**
  - **不会**。`PopupPositioner.CalculateBounds` 会自动检测主轴溢出：例如 `BottomStart` 超出视口底部且上方空间更宽裕时自动翻转为 `TopStart`，并通过 `ViewportMargin`（默认 `8f`）钳制坐标。`MacPopover` 还会根据 `ResolvedPlacement` 自动翻转指向箭头（Beak）的方向。

- **Q3：窗口缩放（Resize）后已打开的弹窗位置偏移了怎么办？**
  - 当你自行维护独立的 `MacPopupLayer`（非 `MacWindowRoot.PopupLayer`）时，请在容器 `Arrange` 或窗口 `Resized` 后调用 `popupLayer.RepositionAll()` 以重新计算全部活动弹窗的钳制坐标。

- **Q4：点击浮层外部或按 `Escape` 未关闭弹窗？**
  - 检查打开浮层时是否将 `lightDismiss` 或 `closeOnEscape` 设为了 `false`。
  - 对于模态提示框 `MacAlertDialog`，`MacWindowRoot` 默认禁止点击暗色背景误关（必须点击明确动作按钮），而 `MacSheet` 与 `MacDrawer`（`CloseOnBackdropClick = true`）支持点击外部关闭。
  - 对于 `MacToastManager` 与 `MacNotificationCenter`，气泡之外的空白区域命中测试已做**透明穿透**，不会阻挡下方按钮点击。

---

## 5. 原生剪贴板（`Win32Clipboard` / `X11Clipboard`）、中文 IME 输入与无头测试

### 5.1 剪贴板在桌面与无头测试中的工作机制

- 所有支持文本编辑与复制的控件（`MacTextField`、`MacSearchField`、`MacTextArea`、`MacCodeEditor`、`MacOtpInput`、`MacSelectableText`、`MacColorPicker`）均通过 **`MacWindowRoot.FindFor(this)?.Clipboard`**（即 `IMacClipboard`）读写剪贴板。
- **桌面交互运行**：调用 `root.AttachPlatformWindow(window)` 时，框架会自动执行 `root.Clipboard = window.Clipboard`，在 Windows 上接入基于 Win32 `CF_UNICODETEXT` 的原生剪贴板（`Win32Clipboard`），在 Linux 上接入基于 X11 `CLIPBOARD` / `UTF8_STRING` 的原生剪贴板（`X11Clipboard`），实现与应用外部的无缝复制粘贴。
- **无头渲染与单元测试**：未绑定真实操作系统窗口时，`MacWindowRoot.Clipboard` 默认实例化线程安全的 **`InMemoryClipboard`**，不会触碰宿主 OS 剪贴板，支持并行 CI 测试零冲突：
  ```csharp
  var root = new MacWindowRoot { Clipboard = new InMemoryClipboard() };
  root.Clipboard.SetText("Hello MacUI.Sharp");
  // 随后派发 Ctrl+V / Cmd+V 按键即可在无头测试中验证粘贴行为
  ```

### 5.2 中文 / 日文 / 韩文 IME 候选跟随与 Emoji 输入排查

| 平台 | 内置支持机制 | 常见异常与排查建议 |
| :--- | :--- | :--- |
| **Windows (Win32)** | `Win32Window` 完整集成 `imm32.dll`：通过 `MacWindowRoot.SyncImeCaretRect()` → `SetImeCaretRect(dipRect)` 调用 `ImmSetCompositionWindow` / `ImmSetCandidateWindow` 实时跟随输入框光标；处理 `WM_IME_STARTCOMPOSITION` / `WM_IME_COMPOSITION`（`GCS_COMPSTR` & `GCS_RESULTSTR`）向控件派发预编辑下划线文本，并通过 `WM_CHAR` 代理对拼装支持四字节 Emoji | 1. 确认输入框已聚焦（`root.FocusManager.FocusedElement != null`）；<br/>2. 自定义编辑控件请覆写 `GetImeCaretRect()` 返回光标 DIP 矩形，候选窗就会自动精准贴靠；<br/>3. 若自写 Win32 消息循环，**切勿漏掉 `TranslateMessage(ref msg)`**。 |
| **Linux (X11)** | `X11Window` 启动时通过 `XOpenIM` + `XCreateIC` 建立 XIM 上下文，事件循环先经 `XFilterEvent` 交由 fcitx5 / IBus 处理拼写，再通过 `Xutf8LookupString`（支持动态扩容 `XBufferOverflow`）提交完整 UTF-8 中文/CJK/Emoji 文本 | 若无法切出中文输入法，请在终端检查环境变量：`LC_CTYPE=zh_CN.UTF-8`（或 `en_US.UTF-8`）、`XMODIFIERS=@im=fcitx`（或 `@im=ibus`），并确认已安装 fcitx5/ibus 的 XIM 模块（如 `fcitx5-frontend-gtk3` / `ibus` XIM 守护服务）。 |

---

## 6. GPU 后端诊断、强制软件渲染与 Demo CLI 参数

### 6.1 如何确认当前生效的渲染后端？

检查 `IPlatformWindow.ActiveBackend` 与 `IPlatformWindow.BackendDiagnostics`：

```csharp
var diag = window.BackendDiagnostics;
Console.WriteLine($"Active Backend: {diag.SelectedBackend} — {diag.RendererDescription}");
foreach (var item in diag.Attempts)
{
    Console.WriteLine($"  {item.Backend}: {(item.Succeeded ? "SUCCEEDED" : "FAILED")} ({item.Reason})");
}
```

### 6.2 如何强制启用 CPU 软件渲染模式？

当需要排查驱动问题、在无 GPU 服务器运行，或进行确定性像素验证时，配置 `MacPlatformOptions.PreferredBackends`：

```csharp
var platformOptions = new MacPlatformOptions
{
    PreferredBackends = new[] { RenderBackendType.Software }
};
```

Windows 下将直接使用 `Win32 DIBSection` CPU 渲染，Linux 下将直接使用 `X11 XPutImage` CPU 渲染。

### 6.3 自定义后端优先级（例如优先原生 WGL 或开启 Vulkan 探测）

```csharp
var platformOptions = new MacPlatformOptions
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

### 6.4 Showcase Demo 命令行诊断参数速查

```bash
# 以英文界面启动并预开启实验性 macOS 神奇最小化效果，直接进入 Pro Studio 页
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --lang en --genie --page prostudio

# 预开启 Scale 缩放最小化效果
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --scale-effect

# 强制 CPU 软件渲染或启用 Vulkan 探测启动 Demo
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --software
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --vulkan

# 离屏软件渲染单页 2x Retina PNG 截图（验证渲染API，无需 GPU 或显示器）
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --theme dark --style glass --screenshot out/dark-glass.png

# 离屏批量导出全部 14 页 2x Retina PNG，或导出 Genie Effect 形变演示图
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --screenshot-all out/gallery
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --screenshot-genie out/genie.png
```

---

## 7. 虚拟机、远程桌面与老旧核显（`llvmpipe` / `SVGA3D`）自动恢复

### 现象说明

在 VMware、VirtualBox、QEMU/KVM、WSL2 早期镜像或 Windows RDP 远程桌面中，OpenGL / EGL 往往由软件模拟层提供（例如 Mesa `llvmpipe`、`softpipe`、VMware `SVGA3D` 或 Windows `Microsoft Basic Render Driver`）。这些实现与 Skia GPU 管线组合时，经常出现**黑屏、高延迟、文字锯齿甚至进程崩溃**。

### MacUI.Sharp 的内置保护机制

默认情况下 `MacPlatformOptions.EnableDriverBlacklist = true`，`GpuDriverBlacklist` 会自动识别上述渲染器标识并安全跳过该 GPU 后端，直接无缝切换至稳定的 CPU `Software` 呈现器。

### 如何追加自定义黑名单或临时关闭黑名单？

```csharp
// 追加企业内网特定老旧显卡关键字
var options = new MacPlatformOptions
{
    EnableDriverBlacklist = true,
    AdditionalBlacklistedRenderers = new[] { "LegacyVirtualGL", "Intel(R) HD Graphics 2000" }
};

// 仅在调试驱动时临时关闭黑名单（生产环境不推荐）
var debugOptions = new MacPlatformOptions
{
    EnableDriverBlacklist = false
};
```

---

## 8. Linux X11 系统运行依赖、Wayland 与无头容器检查

在干净的 Linux 桌面或容器环境中运行 MacUI.Sharp 应用前，请确认系统已安装 X11、字体配置及图形运行库。

### Debian / Ubuntu

```bash
sudo apt-get update
sudo apt-get install -y \
    libx11-6 \
    libfontconfig1 \
    libfreetype6 \
    libegl1 \
    libgl1 \
    libgles2 \
    fonts-noto-core \
    fonts-noto-cjk
```

### Fedora / RHEL / Rocky Linux

```bash
sudo dnf install -y \
    libX11 \
    fontconfig \
    freetype \
    mesa-libEGL \
    mesa-libGL \
    google-noto-sans-cjk-fonts
```

### Arch Linux

```bash
sudo pacman -S --needed \
    libx11 \
    fontconfig \
    freetype2 \
    mesa \
    noto-fonts \
    noto-fonts-cjk
```

### Wayland 桌面说明

MacUI.Sharp Linux 后端当前直连原生 X11 协议。在 GNOME / KDE Plasma / Sway / Hyprland 等现代 Wayland 桌面会话中，请确保系统已启用 **XWayland** 且 `DISPLAY` 环境变量有效（例如 `DISPLAY=:0`）。若遇到 EGL 驱动异常，可结合 `--software` 或 `PreferredBackends = new[] { RenderBackendType.Software }` 稳定运行。

### 无头 CI / 容器运行（Xvfb 或离屏导出）

- **执行单元测试**：`MacUI.Sharp.Tests` 全套测试采用 `RecordingCanvas`、`InMemoryClipboard` 与 `SkiaSurfaceHost.CreateSoftware`，**完全不需要 X11 显示服务器**，可在裸 Docker 容器中直接运行 `dotnet test`。
- **导出 Demo 截图**：运行 Showcase Demo 的 `--screenshot` 与 `--screenshot-all` 模式同样使用纯软件离屏渲染，无需配置 `DISPLAY` 环境变量。
- **启动真实 X11 窗口集成测试**：在无显示器 Linux 主机上可使用 `xvfb-run -a dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --software`。

---

## 9. 高分屏（HiDPI / 4K / 多屏混搭）清晰度排查

Windows 在 125% / 150% / 200% 缩放下，如果应用进程没有在最早阶段声明 **Per-Monitor V2 DPI 感知**，系统会先按 100% 绘制再把画面直接拉大，导致文字发虚。

### 推荐配置（与 AntdUI / WinForms 高分屏方案一致）

1. **在 Windows 可执行项目中添加 `app.manifest`**（仓库示例 `samples/MacUI.Sharp.Demo/app.manifest` 已内置），声明 `PerMonitorV2` 与 Windows 10/11 兼容项：
   ```xml
   <application xmlns="urn:schemas-microsoft-com:asm.v3">
     <windowsSettings>
       <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
       <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2, PerMonitor</dpiAwareness>
     </windowsSettings>
   </application>
   ```
   并在 `.csproj` 中引用：
   ```xml
   <ApplicationManifest Condition="'$(OS)' == 'Windows_NT'">app.manifest</ApplicationManifest>
   ```
2. **`.NET Framework 4.8` 项目同时补充 `App.config`**（示例已内置）：
   ```xml
   <configuration>
     <System.Windows.Forms.ApplicationConfigurationSection>
       <add key="DpiAwareness" value="PerMonitorV2" />
       <add key="EnableWindowsFormsHighDpiAutoResizing" value="true" />
     </System.Windows.Forms.ApplicationConfigurationSection>
   </configuration>
   ```
3. **调整文字清晰度模式（ClearType 亚像素 + 物理像素对齐）**：
   框架默认启用 `MacTextRenderingMode.Auto`（ClearType 亚像素 + 网格微调 + 物理像素基线对齐），也可通过 `MacConfig` 或 `MacApp` 按需切换：
   ```csharp
   // 方式 A：通过 MacApp 链式启动
   MacApp.Create()
       .UseHighDpi(true)
       .UseTextRendering(MacTextRenderingMode.ClearTypeGridFit)
       .UseContent(...)
       .Run();

   // 方式 B：运行时随时切换并立即重绘所有窗口
   MacConfig.SetTextRenderingMode(MacTextRenderingMode.AntiAliasGridFit);
   ```

| 症状 | 可能原因 | 解决方法 |
| :--- | :--- | :--- |
| Windows 125%/150%/200% 缩放下文字发虚 | 缺少 `app.manifest` 的 `PerMonitorV2` 声明，或 Windows 兼容性设置强制覆盖了系统缩放 | 添加 `app.manifest`（`net48` 同时添加 `App.config`），保持 `EnablePerMonitorDpi = true`，并确认可执行文件“属性 → 兼容性 → 更改高 DPI 设置”未勾选旧版系统缩放覆盖 |
| 窗口四角出现黑色缺口或双层锯齿圆角 | 不透明 Win32 窗口在 Windows 11 DWM 原生圆角内叠加了二次透明裁切 | 已在框架内自动处理：不透明 Win32 窗口由 Windows 11 DWM 原生圆角平滑裁切，Linux 32 位 ARGB 窗口与离线 PNG 截图继续保留透明超椭圆圆角 |
| 拖动窗口到副屏后尺寸比例未更新 | 外部自定义宿主未订阅 `DpiChanged` 重建布局 | 使用默认 `Win32PlatformHost` / `LinuxPlatformHost`；它们在 `WM_DPICHANGED` 后会自动刷新 `DpiScale` 并触发重绘 |
| Linux 高分屏文字偏小 | X11 未设置 `Xft.dpi` 或缩放环境变量 | 在 `~/.Xresources` 中配置 `Xft.dpi: 192`（2x 缩放）并执行 `xrdb -merge ~/.Xresources`，或启动前导出 `GDK_SCALE=2` |
| 1px 分割线在 125% / 150% 缩放下粗细不一 | 自定义绘制未对齐物理像素 | 绘制 1px 细描边时可使用逻辑线宽 `1f` 或 `0.5f` 并配合柔和透明度（如 `MacColor.FromRgba(0, 0, 0, 0.12)`），使抗锯齿呈现苹果原生 hairline 质感 |

---

## 10. 字体与中日韩（CJK）文本回退说明

macOS 默认使用 **SF Pro Display / SF Pro Text / SF Mono** 与 **PingFang SC**；在 Windows 与 Linux 上，这些字体通常未预装。`MacUI.Sharp.Skia.SkiaTypefaceCache` 内置多级跨平台回退链并针对不同字重（`UltraLight` 到 `Black`）进行缓存：

- **西文与系统 UI 字体回退顺序**：
  - Windows：`SF Pro Text` / `SF Pro Display` → `Segoe UI Variable` / `Segoe UI` → `Arial` → 系统默认字体
  - Linux：`SF Pro Text` → `Inter` / `Noto Sans` / `Ubuntu` / `DejaVu Sans` → FontConfig 默认匹配
- **等宽字体回退顺序**：`SF Mono` → `Cascadia Mono` / `Consolas` / `JetBrains Mono` / `DejaVu Sans Mono`
- **中文 / 日文 / 韩文字符回退**：当首选西文字体不包含某个 Unicode 码位（如汉字或 Emoji）时，`SkiaTypefaceCache` 通过 `SKFontManager.Default.MatchCharacter(...)` 自动查找包含该字符的系统字体（Windows 下自动命中 `Microsoft YaHei UI` / `Segoe UI Symbol`，Linux 下自动命中 `Noto Sans CJK SC` / `WenQuanYi Micro Hei`）。

### Linux 中文显示为“豆腐块”（口口口）怎么办？

说明容器或精简发行版未安装 CJK 字体包。安装 `fonts-noto-cjk`（Ubuntu/Debian）或 `noto-fonts-cjk`（Arch）后执行 `fc-cache -fv` 刷新字体缓存即可立刻恢复正常渲染。

---

## 11. 构建与 xUnit v3 测试常见问题

### Q1：运行 `dotnet test` 时提示运行器相关警告或找不到测试？

MacUI.Sharp 采用最新一代 **xUnit v3 + Microsoft Testing Platform (`xunit.v3.mtp-v1`)**，仓库根目录的 `global.json` 已声明 `"runner": "Microsoft.Testing.Platform"`。请确保在仓库根目录下运行：

```bash
# 运行全部 5 个目标框架（net48;net8.0;net9.0;net10.0;net11.0）
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj
```

也可以直接运行单个目标框架，例如：

```bash
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net9.0
dotnet test --project tests/MacUI.Sharp.Tests/MacUI.Sharp.Tests.csproj --framework net48
```

### Q2：本机未安装 .NET 11 预览版 SDK 时如何编译指定版本？

`Directory.Build.props` 默认开启 `net48;net8.0;net9.0;net10.0;net11.0` 多目标构建。如果本机仅安装了部分 SDK（例如 .NET 8 / 9 / 10），可以通过 `-f` 指定单个目标框架编译或测试，或在命令行覆盖属性：

```bash
dotnet build MacUI.Sharp.sln -p:MacUITargetFrameworks="net48;net8.0;net9.0;net10.0"
```

### Q3：为什么 `MacUI.Sharp.Tests` 项目里没有 `Program.cs` 却设置了 `<OutputType>Exe</OutputType>`？

这是 `xunit.v3.mtp-v1` 的标准设计：xUnit v3 会在编译期自动生成测试进程入口点。**切勿**在测试项目中手动添加 `Program.cs`，否则会产生重复入口点编译错误（`CS0017`）。

---

## 12. 实验性功能：macOS 神奇最小化 / 恢复效果（Genie Effect）常见问题

### Q1：为什么点击最小化按钮没有看到神奇 S 曲线效果？

神奇最小化/恢复属于**显式开启的实验性功能**，默认值为 `MacWindowMinimizeEffect.None`。你可以通过以下任意一种方式启用：

- **启动配置**：在 `MacWindowOptions.TransitionOptions` 中设置 `MinimizeEffect = MacWindowMinimizeEffect.Genie`（或 `Scale`）；
- **运行时切换**：设置 `window.MinimizeEffect = MacWindowMinimizeEffect.Genie; window.MinimizeEffectDurationMs = 360;`；
- **官方 Demo**：通过 `--genie` 启动，或在「专业开发与实验室 (Pro Studio)」页打开开关并点击「立即演示神奇效果」（`window.PlayMinimizeEffectPreview()`）。

### Q2：为什么在无合成器 Linux X11 或基础远程桌面中没有播放透明变形？

- **Linux X11**：`X11GenieAnimator` 需要 32 位 ARGB TrueColor 视觉与运行中的 X11 合成器（如 Mutter、KWin、Picom）。如果环境缺少 32 位 ARGB 视觉（例如极简 WM 或默认 24 位 Xvfb），框架会自动安全降级为标准 `XIconifyWindow`，避免黑底闪烁。
- **Windows**：若在低配或高分辨率 4K 屏幕上希望提高帧流畅度，可将 `MacWindowTransitionOptions.MeshColumns` / `MeshRows` 保持默认的 `24 × 32` 或调为 `18 × 24`，并将 `DurationMs` 设置在 `320–400` ms 左右。

---

## 13. 自定义 `MacLocalization` 多语言字典与实时热切换

### Q1：如何在应用启动时设为默认中文，或覆盖内置控件的个别文案？

`MacLocalization.Current` 默认为 `"en-US"`。在构造窗口树之前设置 `CurrentLanguage`，即可让全部内置日历、表格、图表、文件对话框和专业控件以目标语言呈现：

```csharp
using MacUI.Sharp.Localization;

MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified; // "zh-CN"

// 覆写单个内置键（例如把警示框“好”改为“确定”）
MacLocalization.Current.SetTranslation("zh-CN", "common.ok", "确定");
```

### Q2：运行时调用 `ToggleChineseEnglish()` 后，我自己写的 `MacLabel` 为什么没变？

内置控件的默认提示词（如日历月份、搜索占位词、空状态文本）在绘制时动态查询 `MacLocalization.Current`，但应用层在构造时直接传给 `new MacLabel("固定文本")` 的字符串不会自动回写。请订阅 `MacLocalization.Current.LanguageChanged` 事件刷新你的页面标签（或像官方 Demo 一样重建当前视图），并在事件回调末尾调用 `windowRoot.InvalidateMeasure()`。

### Q3：新增第三方语言（如 `ja-JP` / `de-DE`）时，漏翻的词条会崩溃吗？

不会。`MacLocalization.Get(key, fallback)` 严格按照 **`CurrentLanguage -> en-US -> fallback -> key`** 回退链查找，永远不会抛出 `KeyNotFoundException`。

---

## 14. 按需渲染节能（`RenderOnDemand`）与自定义控件动画唤醒

### Q1：为什么启用 `RenderOnDemand = true` 后应用静止时 CPU 几乎为 0%？

从架构上，`MacPlatformOptions.RenderOnDemand`（默认 `true`）让 Win32 / Linux 宿主在每帧结束前查询 `MacWindowRoot.HasPendingRender`。只要当前没有视觉/布局脏区失效、没有全局 `AnimationClock` 动画，也没有可见子控件的 `HasActiveAnimation == true`，宿主即停止无效重绘，转为等待系统事件的空闲状态（Windows `MsgWaitForMultipleObjects` / Linux `TryWaitForDisplayEvent`）。

### Q2：我写的自定义控件在 `OnAnimationTick` 中更新弹簧，为什么在 `RenderOnDemand = true` 下只动了一帧就停了？

请确认你的自定义 `MacElement` 覆写了 **`HasActiveAnimation`** 属性：

```csharp
public override bool HasActiveAnimation => !_mySpring.IsSettled;
```

只有当 `HasActiveAnimation` 返回 `true`（或者持续调用 `InvalidateVisual()`）时，宿主消息循环才会继续按 `TargetFps` 派发下一帧 `OnAnimationTick`；弹簧收敛稳定后返回 `false`，窗口即可重新进入低占用待机状态。若做满帧率 GPU 压力测试，可在 `MacPlatformOptions` 中显式设置 `RenderOnDemand = false`。

---

## 15. 双向滚动（`MacScrollViewer`）与独立水平 `MacScrollBar` 常见误区

- **Q1：为什么放进 `MacScrollViewer` 的超宽内容没有出现底部水平滚动条？**
  - `MacScrollViewer.HorizontalScrollEnabled` 默认值为 `false`（常规文档与设置页仅纵向滚动并自动换行）。需要左右平移画布、宽表格或代码时，请显式开启：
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
  - 按住 **`Shift` 键 + 上下滚动鼠标滚轮**，当 `HorizontalScrollEnabled = true` 时，`MacScrollViewer` 会自动将垂直滚轮增量映射为水平滚动；触摸板双指左右滑动则原生响应 `DeltaX`。
- **Q3：为什么单元测试中调用滚轮后 `ScrollOffsetY` 没有立刻等于目标值？**
  - 当 `SmoothScrolling = true` 且元素挂在 `MacWindowRoot` 树中时，滚轮会先更新目标偏移并经由 `OnAnimationTick(dt)` 做指数平滑逼近。如需立即跳转，可调用 `scroller.ScrollTo(x, y)`，或在测试中设置 `scroller.SmoothScrolling = false` / 推进 `root.StepAnimations(...)`。
- **Q4：切勿将自带虚拟滚动的控件嵌套在无界高度 `MacScrollViewer` 内！**
  - `MacDataGrid`、`MacVirtualListView`、`MacTreeView`、`MacCodeEditor` 与 `MacColumnView` 均已内置滚动器与虚拟化切片，请直接给它们提供有界高度（如放在 `MacGrid` 的 `Star(1f)` 行或 `MacSplitView` 窗格内）。
