import { defineConfig } from 'vitepress'
import { withMermaid } from 'vitepress-plugin-mermaid'

export default withMermaid(
  defineConfig({
    title: 'MacUI.Sharp',
    description:
      '面向 Windows 与 Linux 的 C# 仿 macOS 桌面 UI 框架，提供经典 Sequoia 和液态玻璃风格，支持 .NET 4.8 与 .NET 8–11',
    lang: 'zh-CN',
    base: '/MacUI.Sharp/',
    cleanUrls: true,
    lastUpdated: true,
    ignoreDeadLinks: false,

    head: [
      ['link', { rel: 'icon', type: 'image/svg+xml', href: '/MacUI.Sharp/logo.svg' }],
      ['meta', { name: 'theme-color', content: '#14B8A6', media: '(prefers-color-scheme: light)' }],
      ['meta', { name: 'theme-color', content: '#0F172A', media: '(prefers-color-scheme: dark)' }],
      ['meta', { property: 'og:type', content: 'website' }],
      ['meta', { property: 'og:title', content: 'MacUI.Sharp — 跨平台 C# 仿 macOS 桌面 UI 框架' }],
      [
        'meta',
        {
          property: 'og:description',
          content:
            '面向 Windows 与 Linux 的 C# 仿 macOS UI 框架，内置 125 个控件与实验性神奇最小化效果，支持 .NET 4.8 及 .NET 8–11。'
        }
      ],
      [
        'meta',
        {
          property: 'og:image',
          content: 'https://xiaobai-lethe.github.io/MacUI.Sharp/images/studio-overview-light.png'
        }
      ]
    ],

    themeConfig: {
      logo: '/logo.svg',
      siteTitle: 'MacUI.Sharp',

      search: {
        provider: 'local',
        options: {
          translations: {
            button: {
              buttonText: '搜索文档与 125 控件',
              buttonAriaLabel: '搜索文档'
            },
            modal: {
              noResultsText: '未找到相关内容',
              resetButtonTitle: '清除查询',
              footer: {
                selectText: '选择',
                navigateText: '切换',
                closeText: '关闭'
              }
            }
          }
        }
      },

      nav: [
        { text: '首页', link: '/' },
        { text: '快速开始', link: '/usage/getting-started' },
        { text: '125 控件百科', link: '/usage/controls-guide' },
        { text: '专业控件与神奇效果', link: '/usage/pro-controls-and-genie' },
        { text: '架构开发', link: '/development/architecture' },
        { text: '排错帮助', link: '/help/faq-and-troubleshooting' },
        {
          text: 'V0.9-RC2',
          items: [
            { text: 'GitHub 仓库', link: 'https://github.com/xiaobai-Lethe/MacUI.Sharp' },
            { text: 'Releases 发布记录 (0.9.0-rc.2)', link: 'https://github.com/xiaobai-Lethe/MacUI.Sharp/releases' },
            { text: 'Issues 问题反馈', link: 'https://github.com/xiaobai-Lethe/MacUI.Sharp/issues' }
          ]
        }
      ],

      sidebar: [
        {
          text: '入门与视觉系统',
          collapsed: false,
          items: [
            { text: '快速开始', link: '/usage/getting-started' },
            { text: '统一工具类与快捷入口', link: '/usage/unified-helpers' },
            { text: '性能模式、帧率解锁与渲染优化', link: '/usage/performance-and-frame-rate' },
            { text: '无头测试与 DevTools', link: '/usage/headless-and-devtools' },
            { text: '桌面平台、NativeAOT 与脚手架', link: '/usage/v02-platform-and-dx' },
            { text: '主题、液态玻璃与多语言', link: '/usage/theming-and-liquid-glass' }
          ]
        },
        {
          text: '125 控件与交互体系',
          collapsed: false,
          items: [
            { text: '125 控件百科指南', link: '/usage/controls-guide' },
            { text: '专业新控件与神奇效果', link: '/usage/pro-controls-and-genie' },
            { text: '数据绑定与弹出层', link: '/usage/data-binding-and-popups' },
            { text: '菜单、聚光灯与浮层', link: '/usage/menus-and-overlays' },
            { text: '日期时间取色与展示', link: '/usage/pickers-and-display' },
            { text: '企业表格、树与图表', link: '/usage/enterprise-data-and-charts' }
          ]
        },
        {
          text: '核心架构与平台开发',
          collapsed: false,
          items: [
            { text: '核心架构与渲染API', link: '/development/architecture' },
            { text: 'Win32 & Linux (X11/Wayland) 平台后端', link: '/development/platform-backends' },
            { text: '自定义控件与测试指南', link: '/development/custom-controls' },
            { text: 'API 稳定性与打包规范', link: '/development/api-stability-and-packaging' }
          ]
        },
        {
          text: '帮助与排错',
          collapsed: false,
          items: [{ text: '常见问题与排错', link: '/help/faq-and-troubleshooting' }]
        }
      ],

      socialLinks: [
        { icon: 'github', link: 'https://github.com/xiaobai-Lethe/MacUI.Sharp' }
      ],

      editLink: {
        pattern: 'https://github.com/xiaobai-Lethe/MacUI.Sharp/edit/main/docs/:path',
        text: '在 GitHub 上编辑此页'
      },

      outline: {
        level: [2, 3],
        label: '本页目录'
      },

      docFooter: {
        prev: '上一篇',
        next: '下一篇'
      },

      lastUpdated: {
        text: '最后更新于',
        formatOptions: {
          dateStyle: 'medium',
          timeStyle: 'short'
        }
      },

      returnToTopLabel: '回到顶部',
      sidebarMenuLabel: '文档导航',
      darkModeSwitchLabel: '外观切换',
      lightModeSwitchTitle: '切换到浅色模式',
      darkModeSwitchTitle: '切换到深色模式',

      footer: {
        message: '基于 MIT 协议开源 · 支持 .NET Framework 4.8 与 .NET 8 / 9 / 10 / 11',
        copyright: 'Copyright © 2026 MacUI.Sharp Contributors'
      }
    }
  })
)
