# MacUI.Sharp Studio Demo（Windows x64 演示包）

这是 **[MacUI.Sharp](https://github.com/xiaobai-Lethe/MacUI.Sharp)** 的官方交互式桌面演示程序包，完整展示 14 个分类页面、125 个仿 macOS 控件、经典 Sequoia / 液态玻璃双风格、中英文实时切换、窗口最小化/全屏过渡动画，以及性能模式与自由帧率设置。

## 包含的 .NET 版本包

GitHub Packages 为全部 5 个受支持的 .NET 版本分别提供独立的演示包：

| GitHub Packages 包名 | 目标框架 | 运行环境要求 |
| :--- | :--- | :--- |
| `MacUI.Sharp.Demo.Net48` | `.NET Framework 4.8` | Windows 10 / 11 内置 .NET Framework 4.8（开箱即用） |
| `MacUI.Sharp.Demo.Net8` | `.NET 8.0` | .NET 8.0 Runtime (x64) |
| `MacUI.Sharp.Demo.Net9` | `.NET 9.0` | .NET 9.0 Runtime (x64) |
| `MacUI.Sharp.Demo.Net10` | `.NET 10.0` | .NET 10.0 Runtime (x64) |
| `MacUI.Sharp.Demo.Net11` | `.NET 11.0` | .NET 11.0 Runtime (x64) |

## 如何运行

1. 从 **[GitHub Releases](https://github.com/xiaobai-Lethe/MacUI.Sharp/releases)** 直接下载对应版本的 `.zip` 压缩包，**或**从 GitHub Packages 下载 `.nupkg` 并将后缀改为 `.zip` 解压。
2. 进入 `tools/<tfm>/win-x64/` 目录，双击运行 **`MacUI.Sharp.Demo.exe`**。
3. 常用启动参数：
   - `--lang en` / `--lang zh`：指定初始语言
   - `--theme dark` / `--style classic`：指定初始深浅色与风格
   - `--genie`：预开启神奇最小化效果
   - `--perf-mode high|balanced|powersaver`、`--fps auto|unlimited|144`、`--show-hud`：配置性能模式、帧率上限与监控浮窗

---

## English

Official interactive **MacUI.Sharp** Studio Demo binary bundle for Windows x64 showcasing all 14 categories, 125 macOS-style controls, Classic Sequoia & Liquid Glass visual styles, live Chinese/English switching, window minimize/maximize animations, and performance/FPS controls.

- Download the ready-to-run `.zip` from **[GitHub Releases](https://github.com/xiaobai-Lethe/MacUI.Sharp/releases)**, or extract `tools/<tfm>/win-x64/` from the `.nupkg` in GitHub Packages and launch **`MacUI.Sharp.Demo.exe`**.
- Documentation: https://xiaobai-lethe.github.io/MacUI.Sharp/
