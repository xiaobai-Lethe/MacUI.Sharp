---
layout: home
title: MacUI.Sharp
titleTemplate: 写实级 Apple macOS Sequoia & Tahoe 液态玻璃 C# UI 框架

hero:
  name: MacUI.Sharp
  text: 写实级 Apple macOS C# UI 框架
  tagline: 为 Windows 与 Linux 桌面打造的 Classic Sequoia & macOS 26 Tahoe 液态玻璃原生 UI 框架 — 125 个拟真控件 · 实验性神奇最小化效果 · 严格支持 .NET 4.8 至 .NET 11
  image:
    src: /images/studio-overview-light.png
    alt: MacUI.Sharp 14页双语工作台
  actions:
    - theme: brand
      text: 快速开始 →
      link: /usage/getting-started
    - theme: alt
      text: 125 控件百科
      link: /usage/controls-guide
    - theme: alt
      text: 神奇效果与新控件
      link: /usage/pro-controls-and-genie
    - theme: alt
      text: GitHub 仓库
      link: https://github.com/xiaobai-Lethe/MacUI.Sharp

features:
  - icon: ✦
    title: 双视觉代际与 OKLCH 色彩引擎
    details: 一键切换 Classic（macOS Sequoia）与 Liquid Glass（macOS 26 Tahoe）液态玻璃视觉代际，内置连续曲率 Apple Squircle 圆角、OKLCH 感知均匀色彩体系、8 种苹果强调色与深浅模式实时响应。
  - icon: ❖
    title: 125 个拟真控件与 14 页双语工作台
    details: 涵盖导航分栏、液态胶囊按钮、聚光灯命令面板、日期时间取色器、弹出层、代码编辑器与企业数据图表，全套内建中英双语 MacLocalization 本地化并随附 14 页交互式 Showcase 工作台。
  - icon: ◈
    title: 实验性 macOS 神奇效果与原生托盘
    details: 原创基于三次贝塞尔漏斗网格变形的实验性 Genie Effect（神奇最小化与还原过渡动画），同步集成 Win32 与 Linux X11 原生系统托盘图标、上下文菜单与桌面通知。
  - icon: ⬡
    title: 严格 5-TFM 与 2,065 项自动化单测
    details: 单一代码库原生面向 .NET Framework 4.8 与 .NET 8 / 9 / 10 / 11 五目标编译（零 netstandard2.0 妥协），配合 RecordingCanvas 无头断言画布与 2,065 项单元测试保障零回归。
  - icon: ⚡
    title: 按需渲染节能循环与真实 CJK 测量
    details: 静止界面零空转耗电的事件驱动重绘机制、Skia LRU 路径与圆角缓存、RK4 弹簧物理动画引擎，以及基于真实 SKFont 字形度量的高精中英混排排版。
  - icon: ⌘
    title: 零第三方窗口库 · 原生双平台后端
    details: 直接驱动 Win32（ANGLE D3D11 / WGL / Vulkan / DIBSection / Per-Monitor V2 DPI / Imm32 IME）与 Linux X11（32-bit ARGB / EGL / GLX / XIM），并内置显卡驱动黑名单自动降级。
---

<script setup>
import { withBase } from 'vitepress'
</script>

<section class="macui-home-section">
  <div class="macui-section-header">
    <span class="macui-eyebrow">Real-Time Skia Snapshots</span>
    <h2 class="macui-section-title">像素级拟真 · 真机离屏实拍画廊</h2>
    <p class="macui-section-desc">
      以下界面均由 MacUI.Sharp 框架内置渲染管线直接绘制输出，真实呈现 Classic Sequoia 与 macOS 26 Tahoe 液态玻璃质感、中文排版与交互组件。
    </p>
  </div>
  <div class="macui-gallery">
    <a class="macui-card macui-card-wide" :href="withBase('/usage/pro-controls-and-genie')">
      <div class="macui-card-media">
        <img :src="withBase('/images/genie-effect.png')" alt="MacUI.Sharp 实验性 macOS 神奇最小化效果 Genie Effect" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">Experimental Genie Effect</span>
        <h3 class="macui-card-title">实验性 macOS 神奇最小化效果与专业新控件</h3>
        <p class="macui-card-desc">
          基于三次贝塞尔漏斗曲线网格变形与离屏帧采样，在 Windows 与 Linux 桌面上流畅还原苹果标志性的 Dock 神奇吸入动画，并配套展示原生系统托盘、颜色井与专业工作室组件。
        </p>
        <span class="macui-card-link">探索神奇效果与专业新控件 →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/usage/theming-and-liquid-glass')">
      <div class="macui-card-media">
        <img :src="withBase('/images/prostudio-dark.png')" alt="MacUI.Sharp 深色 Tahoe 液态玻璃工作台" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">Tahoe Liquid Glass · Dark</span>
        <h3 class="macui-card-title">液态玻璃与深浅色双视觉代际</h3>
        <p class="macui-card-desc">
          自动继承的 EffectiveTheme 主题树，提供通透玻璃高光、精细描边与 OKLCH 感知均匀配色体系。
        </p>
        <span class="macui-card-link">查看主题与液态玻璃指南 →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/usage/pickers-and-display')">
      <div class="macui-card-media">
        <img :src="withBase('/images/pickers-zh.png')" alt="MacUI.Sharp 中文本地化日期时间与取色器" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">CJK Localization &amp; Pickers</span>
        <h3 class="macui-card-title">中文日期、时间与 HSB/OKLCH 取色器</h3>
        <p class="macui-card-desc">
          基于真实 SKFont 字形测量的清晰中文排版，开箱支持月历弹窗、时分秒选择与专业调色板。
        </p>
        <span class="macui-card-link">查看选择器与展示组件 →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/usage/enterprise-data-and-charts')">
      <div class="macui-card-media">
        <img :src="withBase('/images/charts-dark.png')" alt="MacUI.Sharp 企业表格、树形视图与图表" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">Enterprise Data &amp; Charts</span>
        <h3 class="macui-card-title">企业级虚拟表格、树视图与交互图表</h3>
        <p class="macui-card-desc">
          高性能行虚拟化 DataGrid、可展开 TreeView 与平滑矢量折线、柱状及环形数据图表。
        </p>
        <span class="macui-card-link">查看数据表格与图表指南 →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/usage/menus-and-overlays')">
      <div class="macui-card-media">
        <img :src="withBase('/images/workspace-dark.png')" alt="MacUI.Sharp 多栏工作区、聚光灯与专业浮层" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">14-Page Studio · Overlays</span>
        <h3 class="macui-card-title">多栏工作区、聚光灯搜索与原生浮层</h3>
        <p class="macui-card-desc">
          覆盖菜单栏、右键菜单、Spotlight 命令面板、Toast 通知与无边框可拖拽分栏的完整桌面体验。
        </p>
        <span class="macui-card-link">查看菜单、聚光灯与浮层 →</span>
      </div>
    </a>
  </div>
</section>

<section class="macui-home-section">
  <div class="macui-section-header">
    <span class="macui-eyebrow">3-Step Quick Start</span>
    <h2 class="macui-section-title">三步启动 14 页双语苹果工作台</h2>
    <p class="macui-section-desc">
      无需安装第三方窗口运行时，一条命令即可在 Windows 或 Linux 上以 <code>net48</code> 或 <code>net8.0–net11.0</code> 体验全部 125 个控件。
    </p>
  </div>
  <div class="macui-quickstart-box">

```bash
# 1. 克隆 MacUI.Sharp 仓库
git clone https://github.com/xiaobai-Lethe/MacUI.Sharp.git
cd MacUI.Sharp

# 2. 运行 14 页双语 Showcase 工作台（可切换 net48 / net8.0 / net9.0 / net10.0 / net11.0）
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0

# 3. 运行全套 2,065 项自动化测试，或无头离屏导出高清 PNG 截图
dotnet test tests/MacUI.Sharp.Tests -f net8.0
dotnet run --project samples/MacUI.Sharp.Demo -f net8.0 -- --screenshot out/preview.png
```

  <div class="macui-quickstart-actions">
    <a class="macui-pill-link primary" :href="withBase('/usage/getting-started')">阅读完整接入文档 →</a>
    <a class="macui-pill-link secondary" :href="withBase('/development/architecture')">查看核心架构与渲染管线</a>
    <a class="macui-pill-link secondary" :href="withBase('/usage/migration-guide')">从 WinForms / WPF / Avalonia 迁移</a>
  </div>
  </div>
</section>
