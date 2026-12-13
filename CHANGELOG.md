# 更新日志 / Changelog

本文档记录 **MacUI.Sharp** 每个公开版本的主要变化。

---

## [V0.1-RC] - 2026-12-14

**MacUI.Sharp** 首个公开候选版本（对应 NuGet 包版本 `0.1.0-rc.1`），面向 Windows（Win32）和 Linux（X11），支持 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`。

### 新增功能

#### 视觉风格与多语言
- **双风格界面**：内置经典 macOS Sequoia 与 macOS 26 液态玻璃（Liquid Glass）两种风格，支持浅色/深色模式和 8 种系统强调色，可随时热切换。
- **内置中英文切换（`MacLocalization`）**：支持应用运行时无刷新切换简体中文与英文，日历、弹窗、引导浮层、图表空态、表格与文件对话框均自动跟随语言变化。

#### 125 个界面控件与组件
- **窗口与表面（14）**：`MacWindowRoot`、`MacTitleBar`、`MacTrafficLights`、`MacToolbar`、`MacSidebar`、`MacCard`、`MacGlassPanel`、`MacBorder`、`MacGroupBox`、`MacDivider`、`MacExpander`、`MacImage`、`MacImagePreview`、`MacWatermark`。
- **布局与双向滚动（10）**：`MacStackPanel`、`MacGrid`、`MacDockPanel`、`MacWrapPanel`、`MacUniformGrid`、`MacViewbox`、`MacResizablePane`、`MacSplitView`、`MacScrollViewer`（支持横向+纵向平滑滚动）、`MacScrollBar`（支持水平/垂直方向）。
- **按钮家族（13）**：`MacPushButton`、`MacIconButton`、`MacToggleButton`、`MacToggleButtonGroup`、`MacSplitButton`、`MacDropDownButton`、`MacRepeatButton`、`MacHyperlinkButton`、`MacFloatButton`、`MacBackButton`、`MacHelpButton`、`MacDisclosureButton`、`MacStepper`。
- **菜单与浮层（12）**：`MacMenuBar`、`MacContextMenu`、`MacCommandPalette`（`⌘K`）、`MacPopover`、`MacPopup`、`MacTooltip`、`MacAlertDialog`、`MacSheet`、`MacDrawer`、`MacToastManager`、`MacNotificationCenter`、`MacTourOverlay`。
- **选择器与开关（13）**：`MacSwitch`、`MacCheckBox`、`MacRadioButton`、`MacSegmentedControl`、`MacPopUpButton`、`MacComboBox`、`MacEditableComboBox`、`MacAutoCompleteBox`、`MacMultiSelect`、`MacCascader`、`MacTagInput`、`MacCheckBoxList`、`MacTransfer`。
- **文本与专业输入（11）**：`MacLabel`、`MacTextField`、`MacSearchField`、`MacTextArea`、`MacNumericUpDown`、`MacOtpInput`、`MacKeyRecorder`、`MacCodeEditor`（支持 C#/JSON/SQL/XML/Markdown 语法高亮、搜索高亮与括号匹配）、`MacFileUploadDragger`、`MacSearchHighlightText`、`MacSelectableText`。
- **日期、时间与取色（7）**：`MacCalendar`、`MacDatePicker`、`MacDateRangePicker`、`MacTimePicker`、`MacColorWell`、`MacColorPicker`、`MacColorView`。
- **反馈与指示器（17）**：`MacAlertBanner`、`MacBadge`、`MacTag`、`MacAvatar`、`MacAvatarGroup`、`MacSkeleton`、`MacEmptyState`、`MacResultView`、`MacProgressBar`、`MacProgressRing`、`MacCapacityIndicator`、`MacSlider`、`MacRangeSlider`、`MacRatingIndicator`、`MacRelevanceIndicator`、`MacBatteryIndicator`、`MacSignalIndicator`。
- **导航与展示（14）**：`MacTabView`、`MacListView`、`MacBreadcrumb`、`MacPagination`、`MacSteps`、`MacPageHeader`、`MacCollapse`、`MacDescriptions`、`MacStatistic`、`MacTimeline`、`MacCarousel`、`MacPipsPager`、`MacMarkdownView`、`MacSvgIcon`（内置 SVG Path 解析器与 26 套常用矢量图标）。
- **数据表格、树与图表（7）**：`MacDataGrid`（支持十万行虚拟滚动）、`MacTableView`、`MacTreeView`、`MacTreeDataGrid`、`MacTreeSelect`、`MacVirtualListView`（支持百万级列表项）、`MacChart`（折线、面积、柱状、堆叠、饼图与环形图）。
- **专业工作区与系统托盘（7）**：`MacDockWorkspace`、`MacColumnView`（Finder 多栏浏览）、`MacPropertyGrid`、`MacStatusBar`、`MacFileDialogView`、`MacChatView`、`MacTrayIcon`（Windows `Shell_NotifyIconW` / Linux 托盘适配）。

#### 平台能力、统一封装与高分屏清晰度
- **统一快捷封装（`MacUI.Sharp.Facades`）**：新增 `MacApp` / `MacAppBuilder`、`MacConfig`、`MacMessage`、`MacNotification`、`MacModal`、`MacDrawerHost`、`MacDispatcher`（含防抖/节流）与 `MacEventHub`，数行代码即可构建桌面应用。
- **Windows 11 原生圆角与 Per-Monitor V2 高分屏**：消除不透明 Win32 窗口四角双层裁切黑边；新增 `PerMonitorV2` 启动清单元数据、ClearType 亚像素与物理像素基线对齐文字渲染（`MacTextRenderingMode`）。
- **按需渲染与增量布局**：界面静止时事件循环自动休眠，减少无谓重绘；加入圆角路径与毛玻璃噪点缓存。
- **真实字体测量与原生中文输入法**：使用 SkiaSharp `SKFont` 测量中英文混排与自动换行；Windows 接入 `Imm32` 实现候选框跟随光标，Linux 接入 `XIM` 支持 UTF-8 中文输入。
- **GPU 自动回退**：Windows 按 `ANGLE (D3D11) → WGL → CPU 软件渲染` 自动回退，Linux 按 `EGL → GLX → CPU 软件渲染` 自动回退，内置异常显卡驱动黑名单。
- **实验性「神奇效果」**：支持仿 macOS 的窗口最小化/还原曲线动画（Genie Effect）与缩放动画（Scale Effect），Windows 使用透明分层窗口渲染并屏蔽系统自带叠影动画。

#### 示例、测试与文档
- 内置 14 页中英双语 Demo（`MacUI.Sharp.Demo`），覆盖全部 125 个控件，并在设置面板中提供实验性神奇效果开关与高分屏文字清晰度切换。
- 426 项 xUnit v3 单元测试在 5 个目标框架上共 2,130 次执行全部通过。
- 上线基于 VitePress 的中文文档站：<https://xiaobai-lethe.github.io/MacUI.Sharp/>。

---

[V0.1-RC]: https://github.com/xiaobai-Lethe/MacUI.Sharp/releases/tag/V0.1-RC
