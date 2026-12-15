<div align="center">

<img src="docs/public/logo.svg" alt="MacUI.Sharp Logo" width="82" />

# MacUI.Sharp

**面向 Windows 和 Linux 的 C# 仿 macOS 桌面 UI 框架**

提供经典 Sequoia 与 macOS 26 液态玻璃两种界面风格，支持 `.NET Framework 4.8` 及 `.NET 8`–`.NET 11`。

<p>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/ci.yml/badge.svg" alt="CI" />
  </a>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/docs.yml">
    <img src="https://github.com/xiaobai-Lethe/MacUI.Sharp/actions/workflows/docs.yml/badge.svg" alt="Docs" />
  </a>
  <a href="https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V1.0-BETA">
    <img src="https://img.shields.io/badge/Version-V1.0--BETA-14B8A6?style=flat-square" alt="Version V1.0-BETA" />
  </a>
  <img src="https://img.shields.io/badge/.NET-4.8%20%7C%208%20%7C%209%20%7C%2010%20%7C%2011-0D9488?style=flat-square" alt=".NET 4.8 - 11" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-MIT-F59E0B?style=flat-square" alt="MIT License" />
  </a>
</p>

**简体中文** · [English](README.en.md) · [在线文档](https://xiaobai-lethe.github.io/MacUI.Sharp/) · [更新日志](CHANGELOG.md) · [参与贡献](CONTRIBUTING.md)

</div>

---

## 界面预览

<div align="center">
  <img src="docs/public/images/studio-overview-light.png" alt="MacUI.Sharp Demo 总览" width="100%" />
</div>

<br/>

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/genie-effect.png" alt="实验性神奇最小化效果" width="100%" /><br/>
      <sub><b>实验性神奇效果（Genie Effect）</b></sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/prostudio-dark.png" alt="深色液态玻璃" width="100%" /><br/>
      <sub><b>深色模式 · 代码编辑器、属性面板与 SVG 图标</b></sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/pickers-zh.png" alt="日期时间与取色" width="100%" /><br/>
      <sub><b>日期、时间与取色器</b></sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/charts-dark.png" alt="图表展示" width="100%" /><br/>
      <sub><b>常用数据图表</b></sub>
    </td>
  </tr>
</table>

---

## 支持环境

| .NET 版本 | Windows | Linux |
| :--- | :---: | :---: |
| **`.NET Framework 4.8`** | ✅ | 🔧 仅编译 |
| **`.NET 8`** (LTS) | ✅ | ✅ |
| **`.NET 9`** | ✅ | ✅ |
| **`.NET 10`** (LTS) | ✅ | ✅ |
| **`.NET 11`** | ✅ | ✅ |

---

## 快速上手

### 运行示例

无需源码编译，可直接前往 **[GitHub Releases](https://github.com/xiaobai-Lethe/MacUI.Sharp/releases)** 或 **[GitHub Packages](https://github.com/xiaobai-Lethe/MacUI.Sharp/packages)** 下载 Windows / Linux 对应 `.NET 4.8 / 8 / 9 / 10 / 11` 版本的演示程序包；或本地源码运行：

```bash
git clone https://github.com/xiaobai-Lethe/MacUI.Sharp.git
cd MacUI.Sharp

dotnet run --project samples/MacUI.Sharp.Demo -f net11.0
```

除了控件演示程序，仓库还提供了仿 Apple Notes 风格的三栏笔记参考应用 **MacNotes**（[`samples/MacNotes`](samples/MacNotes)），运行 `dotnet run --project samples/MacNotes -f net11.0` 即可体验真实桌面应用的界面与交互。

### 最小代码

只需安装聚合包 `MacUI.Sharp.Desktop`（`dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1`），借助 `MacDesktopApp`、`MacConfig` 和 `MacMessage` 等统一封装，几行代码即可拉起跨平台窗口（开箱兼容 JIT、Trimming 与 `PublishAot=true`）：

```csharp
using System;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Theme;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        MacDesktopApp.Create()
            .UseTitle("Hello MacUI.Sharp")
            .UseSize(960, 640)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(MacLocalization.ChineseSimplified)
            .UseMinimizeEffect(MacWindowMinimizeEffect.Genie)
            .UseContent(root =>
            {
                var darkSwitch = new MacSwitch(false, "深色模式");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

                var toastBtn = new MacPushButton("弹出提示", MacButtonVariant.Primary);
                toastBtn.Clicked += () => MacMessage.Success("你好，MacUI.Sharp！");

                return new MacCard("欢迎使用 MacUI.Sharp", "V1.0-BETA")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                        .AddRange(darkSwitch, toastBtn)
                }.WithMargin(24f);
            })
            .Run();
    }
}
```

---

## 获取更多帮助

完整的控件文档、多语言排版、矢量与 Skia 渲染API、主题定制及常见问题，请访问中英双语在线 Wiki：

👉 **https://xiaobai-lethe.github.io/MacUI.Sharp/**

## 参与贡献与开源协议

欢迎提交 [Issue](https://github.com/xiaobai-Lethe/MacUI.Sharp/issues) 或 Pull Request，详情见 [贡献指南](CONTRIBUTING.md)。本项目基于 [MIT License](LICENSE) 开源。
