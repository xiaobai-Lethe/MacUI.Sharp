<div align="center">

<img src="docs/public/logo.svg" alt="MacUI.Sharp Logo" width="82" />

# MacUI.Sharp

**A C# desktop UI framework bringing macOS visuals to Windows and Linux**

Includes classic macOS Sequoia and macOS 26 Liquid Glass styles for `.NET Framework 4.8` and `.NET 8`–`.NET 11`.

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

[简体中文](README.md) · **English** · [Online Wiki](https://xiaobai-lethe.github.io/MacUI.Sharp/) · [Changelog](CHANGELOG.md) · [Contributing](CONTRIBUTING.md)

</div>

---

## Preview

<div align="center">
  <img src="docs/public/images/studio-overview-light.png" alt="MacUI.Sharp Demo Overview" width="100%" />
</div>

<br/>

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/genie-effect.png" alt="Experimental Genie Minimize Effect" width="100%" /><br/>
      <sub><b>Experimental Genie Effect</b></sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/prostudio-dark.png" alt="Dark Liquid Glass" width="100%" /><br/>
      <sub><b>Dark Mode · Code Editor, Property Grid &amp; SVG Icons</b></sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/public/images/pickers-zh.png" alt="Date, Time & Color Pickers" width="100%" /><br/>
      <sub><b>Date, Time &amp; Color Pickers</b></sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/public/images/charts-dark.png" alt="Charts" width="100%" /><br/>
      <sub><b>Charts</b></sub>
    </td>
  </tr>
</table>

---

## Supported Environments

| .NET Version | Windows | Linux |
| :--- | :---: | :---: |
| **`.NET Framework 4.8`** | ✅ | 🔧 Build only |
| **`.NET 8`** (LTS) | ✅ | ✅ |
| **`.NET 9`** | ✅ | ✅ |
| **`.NET 10`** (LTS) | ✅ | ✅ |
| **`.NET 11`** | ✅ | ✅ |

---

## Quick Start

### Run the Demo

Prebuilt Windows x64 and Linux x64 Demo bundles for every supported `.NET` version (`.NET 4.8`, `.NET 8`–`.NET 11`) are available on **[GitHub Releases](https://github.com/xiaobai-Lethe/MacUI.Sharp/releases)** and **[GitHub Packages](https://github.com/xiaobai-Lethe/MacUI.Sharp/packages)**, or run directly from source:

```bash
git clone https://github.com/xiaobai-Lethe/MacUI.Sharp.git
cd MacUI.Sharp

dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --lang en
```

Alongside the control showcase, the repo also includes **MacNotes** ([`samples/MacNotes`](samples/MacNotes)), a real-world 3-pane Apple Notes–style reference app — run `dotnet run --project samples/MacNotes -f net11.0 -- --lang en` to try it out.

### Minimal Example

Install the single-package bundle `MacUI.Sharp.Desktop` (`dotnet add package MacUI.Sharp.Desktop --version 1.0.0-beta.1`), then launch a cross-platform window in just a few lines with `MacDesktopApp`, `MacConfig`, and `MacMessage` (works out of the box under JIT, Trimming, and `PublishAot=true`):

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
            .UseLanguage(MacLocalization.English)
            .UseMinimizeEffect(MacWindowMinimizeEffect.Genie)
            .UseContent(root =>
            {
                var darkSwitch = new MacSwitch(false, "Dark Mode");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);

                var toastBtn = new MacPushButton("Show Message", MacButtonVariant.Primary);
                toastBtn.Clicked += () => MacMessage.Success("Hello from MacUI.Sharp!");

                return new MacCard("Welcome to MacUI.Sharp", "V1.0-BETA")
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

## More Help

For control guides, international typography, vector & Skia rendering APIs, theming, and troubleshooting, visit our bilingual English & Chinese online Wiki:

👉 **https://xiaobai-lethe.github.io/MacUI.Sharp/**

## Contributing & License

Issues and pull requests are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md). Licensed under the [MIT License](LICENSE).
