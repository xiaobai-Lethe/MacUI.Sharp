---
layout: home
title: MacUI.Sharp
titleTemplate: 面向 Windows 与 Linux 的 C# 仿 macOS 桌面 UI 框架

hero:
  name: MacUI.Sharp
  text: 跨平台 C# 仿 macOS 桌面 UI 框架
  tagline: 把经典 Sequoia 与 macOS 26 液态玻璃带到 Windows 和 Linux，内置 125 个常用与专业控件，支持 .NET Framework 4.8 及 .NET 8–11。
  image:
    src: /images/studio-overview-light.png
    alt: MacUI.Sharp 14 页双语工作台预览
  actions:
    - theme: brand
      text: 快速上手 →
      link: /usage/getting-started
    - theme: alt
      text: 无头测试与 F12 DevTools
      link: /usage/headless-and-devtools
    - theme: alt
      text: 桌面平台、NativeAOT 与脚手架
      link: /usage/v02-platform-and-dx
    - theme: alt
      text: 浏览 125 个控件
      link: /usage/controls-guide
    - theme: alt
      text: 神奇效果与新控件
      link: /usage/pro-controls-and-genie
    - theme: alt
      text: GitHub 仓库
      link: https://github.com/xiaobai-Lethe/MacUI.Sharp

features:
  - icon: ✦
    title: 经典 Sequoia 与液态玻璃双风格
    details: 一键切换经典磨砂和 macOS 26 液态玻璃风格，支持浅色、深色模式以及 8 种系统强调色，圆角和毛玻璃效果实时响应。
  - icon: ❖
    title: 125 个控件，覆盖常见与专业场景
    details: 从基础按钮、表单、菜单和日历取色，到虚拟滚动大表格、图表、代码编辑器、属性面板与 Finder 多栏视图，附带 14 页双语 Demo。
  - icon: ◈
    title: 实验性「神奇效果」与系统托盘
    details: 可在设置里体验仿 macOS 的窗口最小化/还原曲线动画（Genie Effect），同时提供 Windows 与 Linux 系统托盘和桌面通知。
  - icon: ⬡
    title: 兼顾老项目与最新 .NET（含 NativeAOT）
    details: 同时支持 .NET Framework 4.8 与 .NET 8 / 9 / 10 / 11，.NET 8–11 支持零反射 MacDesktopApp.Create()、真实 NativeAOT / Trimming 与 SourceLink，并配套双平台 CI 门禁与自动化单元测试。
  - icon: ⚡
    title: 三档性能模式，静止 0% 占用与帧率解锁
    details: 内置极致画质 / 智能均衡 / 极致省电三档配置与持久 GPU 保留层局部重绘，支持自由调节或解锁动画帧率（VSync 开关），静止画面始终 0 FPS 休眠。
  - icon: ⌘
    title: 深度对接 Win32 与 Linux（X11 / Wayland）
    details: 支持 MacUI.Sharp.Desktop 一键安装，内置 342 套矢量图标、Win32 OLE / Xdnd 双向拖放与富格式剪贴板、MacScreen 多屏与 OS 顶层浮层窗口、真实原生 Wayland 与 XDG Portal、Mica/Acrylic 材质、UIA/AT-SPI2 无障碍及支持 --aot 的官方 dotnet new 脚手架。
  - icon: ⌕
    title: MacUI.Sharp.Headless 与内置 F12 DevTools
    details: 独立 MacUI.Sharp.Headless 测试包支持零窗口、零显示服务器的交互自动化与离屏 Skia 渲染API 黄金 PNG 视觉回归；核心库内置零反射 F12 开发者工具，实时检视视觉树、属性、事件日志、无障碍树与脏矩形热力图。
    link: /usage/headless-and-devtools
    linkText: 查看无头测试与 DevTools 指南
  - icon: ✎
    title: MacNotes 真实实战参考应用
    details: 内置 samples/MacNotes 三栏仿 Apple Notes Markdown 笔记工作室，完整示范 MVVM、MacUndoHistory 撤销重做、语法高亮实时预览、OKLCH 自定义主题、零反射 JSON 自动保存、多窗口弹出编辑、F12 调试与 5-TFM 无头 E2E 测试。
---

<script setup>
import { withBase } from 'vitepress'
</script>

<section class="macui-home-section">
  <div class="macui-section-header">
    <span class="macui-eyebrow">界面实拍</span>
    <h2 class="macui-section-title">真实运行效果预览</h2>
    <p class="macui-section-desc">
      以下截图均由 MacUI.Sharp 自身渲染导出，展示了浅色/深色液态玻璃、中文排版、常用组件以及实验性神奇最小化效果。
    </p>
  </div>
  <div class="macui-gallery">
    <a class="macui-card macui-card-wide" :href="withBase('/usage/pro-controls-and-genie')">
      <div class="macui-card-media">
        <img :src="withBase('/images/genie-effect.png')" alt="MacUI.Sharp 实验性神奇最小化效果" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">V1.0-BETA (1.0.0-beta.1) · 公共 API 冻结、无头测试、F12 DevTools、MacNotes 与 342 矢量图标</span>
        <h3 class="macui-card-title">仿 macOS 神奇最小化效果与专业新控件</h3>
        <p class="macui-card-desc">
          窗口最小化或从任务栏恢复时沿 S 形曲线流畅吸入与展开，可在 Demo 设置中一键开关并随时预览，同时新增代码编辑器、属性面板与系统托盘等组件。
        </p>
        <span class="macui-card-link">查看新控件与神奇效果说明 →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/usage/theming-and-liquid-glass')">
      <div class="macui-card-media">
        <img :src="withBase('/images/prostudio-dark.png')" alt="深色液态玻璃工作台" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">深色模式 · Liquid Glass</span>
        <h3 class="macui-card-title">浅色 / 深色与液态玻璃实时切换</h3>
        <p class="macui-card-desc">
          所有控件自动跟随窗口主题变化，支持自定义强调色，界面层次清晰自然。
        </p>
        <span class="macui-card-link">了解主题与多语言 →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/usage/pickers-and-display')">
      <div class="macui-card-media">
        <img :src="withBase('/images/pickers-zh.png')" alt="中文日历、时钟与取色器" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">中文本地化</span>
        <h3 class="macui-card-title">开箱好用的日历、时钟与取色器</h3>
        <p class="macui-card-desc">
          月历、星期与按钮文案自动随语言切换，搭配模拟时钟表盘与交互式调色板。
        </p>
        <span class="macui-card-link">查看选择器文档 →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/usage/enterprise-data-and-charts')">
      <div class="macui-card-media">
        <img :src="withBase('/images/charts-dark.png')" alt="表格、树视图与矢量图表" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">数据与图表</span>
        <h3 class="macui-card-title">大表格、树形视图与常用图表</h3>
        <p class="macui-card-desc">
          虚拟滚动表格可轻松承载十万行数据，内置折线、面积、柱状与环形图表。
        </p>
        <span class="macui-card-link">查看数据与图表文档 →</span>
      </div>
    </a>
    <a class="macui-card" :href="withBase('/usage/menus-and-overlays')">
      <div class="macui-card-media">
        <img :src="withBase('/images/workspace-dark.png')" alt="多栏工作区、命令搜索与浮层" loading="lazy" />
      </div>
      <div class="macui-card-body">
        <span class="macui-badge">桌面工作区</span>
        <h3 class="macui-card-title">停靠布局、命令面板与消息通知</h3>
        <p class="macui-card-desc">
          内置菜单栏、右键菜单、⌘K 快捷搜索、抽屉面板、Toast 轻提示和文件浏览视图。
        </p>
        <span class="macui-card-link">查看菜单与浮层文档 →</span>
      </div>
    </a>
  </div>
</section>

<section class="macui-home-section">
  <div class="macui-section-header">
    <span class="macui-eyebrow">快速体验</span>
    <h2 class="macui-section-title">三步跑起 Demo 与 MacNotes 看看效果</h2>
    <p class="macui-section-desc">
      只要本地装有 .NET 8 及以上 SDK（或 Windows 上的 .NET Framework 4.8），几秒钟就能把 14 页双语 Demo 或 MacNotes 笔记参考应用跑起来，按 F12 即可随时呼出内置开发者工具。
    </p>
  </div>
  <div class="macui-quickstart-box">

```bash
# 1. 拉取代码（或直接通过 NuGet 安装 MacUI.Sharp.Desktop 1.0.0-beta.1）
git clone https://github.com/xiaobai-Lethe/MacUI.Sharp.git
cd MacUI.Sharp

# 2. 启动 14 页双语 Demo（支持 net48 / net8.0 / net9.0 / net10.0 / net11.0，加 --devtools 自动打开 F12 开发者工具）
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --devtools

# 3. 体验三栏仿 Apple Notes Markdown 笔记实战参考应用 MacNotes
dotnet run --project samples/MacNotes -f net11.0

# 4. 也可以开启实验性神奇效果，或在 Linux 下附加 --wayland 体验原生 Wayland
dotnet run --project samples/MacUI.Sharp.Demo -f net11.0 -- --genie --page prostudio
```

  <div class="macui-quickstart-actions">
    <a class="macui-pill-link primary" :href="withBase('/usage/getting-started')">查看上手教程 →</a>
    <a class="macui-pill-link secondary" :href="withBase('/usage/headless-and-devtools')">无头测试与 F12 DevTools</a>
    <a class="macui-pill-link secondary" :href="withBase('/usage/performance-and-frame-rate')">性能模式与帧率解锁</a>
    <a class="macui-pill-link secondary" :href="withBase('/usage/v02-platform-and-dx')">桌面平台、NativeAOT 与脚手架</a>
    <a class="macui-pill-link secondary" :href="withBase('/development/architecture')">了解内部架构</a>
    <a class="macui-pill-link secondary" :href="withBase('/usage/unified-helpers')">统一快捷封装</a>
  </div>
  </div>
</section>
