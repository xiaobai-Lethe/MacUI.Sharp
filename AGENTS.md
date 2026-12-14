# MacUI.Sharp 项目开发与发布规范

本文件为 **MacUI.Sharp** 仓库的常驻规则，所有面向本仓库的代码修改、问题修复与文档更新必须严格遵循。

## 1. 强制版本递增与发布规范（每次修复必发新版本）

- **禁止原地覆盖已发布版本**：每次修复 Bug、优化体验或新增功能并合入 `main` 后，**必须**递增到一个新的 Release Tag 与 NuGet SemVer 版本号，绝对不允许保持旧版本号不变或覆盖已发布的 NuGet 版本（NuGet.org 同版本不可覆盖）。
  - 候选版本示例：`V0.5-RC3`（`0.5.0-rc.3`）→ `V0.5-RC4`（`0.5.0-rc.4`）→ `V0.5-RC5`（`0.5.0-rc.5`）
  - 正式版本示例：`V0.5.0`（`0.5.0`）→ `V0.5.1`（`0.5.1`）
- **同步更新所有版本引用（杜绝文档漂移）**：每次发版前必须完整同步以下 8 类文件中的版本号、安装命令与发布说明，禁止遗漏任何一项：
  1. `Directory.Build.props`（`<Version>` 与中英文 `<PackageReleaseNotes>`）
  2. `CHANGELOG.md`（顶部新增本次版本条目，并在文末添加 Release 链接）
  3. `templates/MacUI.Sharp.Templates/content/*/MacUI*.csproj`（`content/macui-app/MacUIApp.csproj` 与 `content/macui-mvvm/MacUIMvvmApp.csproj` 中的 `MacUI.Sharp.Desktop` 包版本）
  4. `README.md` 与 `README.en.md`（版本徽章、安装命令版本号与 `MacDesktopApp.Create()` 示例中的版本标注）
  5. `NUGET_README.md`（中英文全部 6 个 NuGet 包安装命令版本号与 `MacDesktopApp.Create()` 快速上手示例）
  6. `package.json`（`"version"` 字段）与 `SECURITY.md`（受支持版本表与 6 个官方 NuGet 包清单）
  7. 核心 `docs/` 文档文件（`docs/.vitepress/config.mts`、`docs/index.md`、`docs/usage/getting-started.md`、`docs/usage/v02-platform-and-dx.md`、`docs/development/architecture.md` 等所有版本/包名/启动示例引用）
  8. 必要时同步更新 `CONTRIBUTING.md`（仓库项目结构、测试与 NativeAOT / Trimming 校验命令）
- **Release 正文必须详细列明本次修复与更新**：每次发版必须在 `CHANGELOG.md` 顶部写入对应版本标题（如 `## [V0.5-RC4] (0.5.0-rc.4) — YYYY-MM-DD`），并分条清晰写出 **问题修复（Fixes）**、**新增/优化（Updates）** 与验证结果；GitHub Actions `Release & Publish NuGet` 会自动将该章节提取为 GitHub Release 正文并附上 NuGet 升级命令，禁止发布空白或仅含版本号的 Release。
- **完整验证后触发发布流水线**：必须先在本地通过全 5 个目标框架 `Release` 零警告编译（`-p:TreatWarningsAsErrors=true`）、全部 xUnit v3 单元测试、NativeAOT / Trimming（`PublishAot=true` / `PublishTrimmed=true`）冒烟校验以及 VitePress 文档构建与死链检测（`npm run docs:build`），再提交推送 `main` 并推送新 Tag，等待 GitHub Actions 的 `CI`、`Release & Publish NuGet` 与 `Deploy VitePress Docs` 全部成功。

## 2. 平台与目标框架约束

- **仅支持 Windows（Win32）与 Linux（X11 / 原生 Wayland）**：不要添加 macOS 平台后端或 macOS 原生依赖包。
- **严格仅支持 5 个目标框架**：`net48;net8.0;net9.0;net10.0;net11.0`，禁止引入 `netstandard2.0` 或其他框架版本。
- **`.NET Framework 4.8` 兼容性**：禁止使用 `Math.Clamp`、`HashCode.Combine`、`OperatingSystem.*`、`Range/Index`、`string.Contains(string, StringComparison)`、`GetValueOrDefault`、`TryAdd` 等 `net48` 缺失 API。

## 3. 渲染与图形稳定性约束

- **GPU 脏矩形局部重绘必须经由持久 GPU 离屏层**：直接面向多缓冲 GPU 交换链（`Wgl`、`AngleEgl`、`Egl`、`Glx`、`Vulkan`、`WaylandEgl`、`WaylandShm`）在 `SwapBuffers` 后不保留上一帧后缓冲内容，严禁直接对其启用脏矩形局部裁剪；GPU 后端启用局部重绘必须通过 `SkiaSurfaceHost` 持久 GPU 离屏层（`IsRetainedGpuLayerActive == true`）光栅化后再单次 `SKBlendMode.Src` Blit 到交换链，避免前后帧交换闪烁。
- **Win32 IME 重入保护**：`Win32Window.ApplyWin32ImePosition` 必须保留重入锁，且 `WM_IME_NOTIFY` 严禁响应 `IMN_SETCOMPOSITIONWINDOW` / `IMN_SETCANDIDATEPOS` 等由 `imm32.dll` 自身同步触发的通知。

## 4. 文档与术语规范

- 统一使用 **渲染API**（不使用「渲染管线」）。
- 不展示「框架迁移指南（Migration Guide）」。
- VitePress 站内所有目录与分类锚点必须严格使用 VitePress 生成的带下划线 slug（如 `#_1-...`），禁止出现失效锚点。
