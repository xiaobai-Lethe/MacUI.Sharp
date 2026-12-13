using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 4: Menus, Popovers, Popups &amp; Spotlight featuring a live embedded <see cref="MacMenuBar"/>,
/// cascading <see cref="MacContextMenu"/> triggers with nested submenus &amp; ⌘ shortcuts,
/// directional-beak <see cref="MacPopover"/> bubbles, interactive frosted <see cref="MacPopup"/>
/// containers, <see cref="MacCommandPalette"/> (⌘K), and <see cref="MacTooltip"/> keycap badges.
/// </summary>
public static class MenusPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("菜单与弹窗", "Menus & Popups"),
            DemoStrings.T(
                "展示 macOS 顶部菜单栏、多级右键菜单、带尖角的气泡弹窗、轻巧毛玻璃浮层、⌘K 快捷搜索与快捷键提示标签。",
                "Explore the macOS top menu bar, nested context menus, beak popovers, frosted popups, ⌘K quick search, and shortcut tooltips.")));

        var commandLog = new MacLabel(
            DemoStrings.T("点击下方任意菜单、弹窗按钮或快捷搜索，体验不同浮层交互。", "Click any menu item, popover trigger, popup, or quick search button below."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void LogAction(string description, MacAlertSeverity severity = MacAlertSeverity.Info)
        {
            commandLog.Text = DemoStrings.F("刚刚执行：{0}", "Last Action: {0}", description);
            ctx.ToastManager.Show(description, severity, 2.5);
        }

        // --- 1. Live Embedded macOS Menu Bar (App / File / Edit / View / Window / Help) ---
        var menuBar = new MacMenuBar { PopupLayer = ctx.Root.PopupLayer };

        menuBar.AddMenu(new MacMenuBarItem(
            "MacUI.Sharp",
            new[]
            {
                MacMenuItem.Action(
                    DemoStrings.T("关于 MacUI.Sharp 示例", "About MacUI.Sharp Demo"),
                    () => ctx.ShowDemoAlert(),
                    icon: MacIconGlyph.Sparkles),
                MacMenuItem.Separator(),
                MacMenuItem.Action(
                    DemoStrings.T("设置…", "Settings…"),
                    () => ctx.ShowDemoSheet(),
                    "⌘,",
                    MacIconGlyph.Settings),
                MacMenuItem.Action(
                    DemoStrings.T("快捷搜索…", "Quick Search…"),
                    () => ctx.OpenCommandPalette(),
                    "⌘K",
                    MacIconGlyph.Search),
                MacMenuItem.Action(
                    DemoStrings.T("切换界面语言（中文 ↔ EN）", "Switch Language (EN ↔ 中文)"),
                    () => ctx.ToggleLanguage(),
                    "⌘L",
                    MacIconGlyph.Palette),
                MacMenuItem.Separator(),
                MacMenuItem.Action(
                    DemoStrings.T("恢复默认设置", "Reset Defaults"),
                    () => ctx.ShowDestructiveAlert(),
                    isDestructive: true)
            },
            isAppMenu: true));

        menuBar.AddMenu(new MacMenuBarItem(
            DemoStrings.T("文件", "File"),
            new[]
            {
                MacMenuItem.Action(
                    DemoStrings.T("新建页面", "New Canvas"),
                    () => LogAction(DemoStrings.T("已新建空白页面 (⌘N)", "Created new canvas (⌘N)"), MacAlertSeverity.Success),
                    "⌘N",
                    MacIconGlyph.Plus),
                MacMenuItem.Action(
                    DemoStrings.T("打开工作区示例…", "Open Workspace…"),
                    () => ctx.NavigateToPage(ShowcaseWindowFactory.PageWorkspace),
                    "⌘O",
                    MacIconGlyph.Folder),
                MacMenuItem.Submenu(
                    DemoStrings.T("打开最近使用", "Open Recent"),
                    new[]
                    {
                        MacMenuItem.Action("MacUI.Sharp.sln", () => LogAction(DemoStrings.T("已打开 MacUI.Sharp.sln", "Opened MacUI.Sharp.sln")), icon: MacIconGlyph.Folder),
                        MacMenuItem.Action("LiquidGlass.sksl", () => LogAction(DemoStrings.T("已打开 LiquidGlass.sksl", "Opened LiquidGlass.sksl")), icon: MacIconGlyph.Sparkles),
                        MacMenuItem.Action("AppleHIG-2026.md", () => LogAction(DemoStrings.T("已打开 AppleHIG-2026.md", "Opened AppleHIG-2026.md")), icon: MacIconGlyph.Layers)
                    },
                    MacIconGlyph.Folder),
                MacMenuItem.Separator(),
                MacMenuItem.Action(
                    DemoStrings.T("保存高清截图", "Save Snapshot"),
                    () => LogAction(DemoStrings.T("已保存 2x 高清 PNG 截图 (⌘S)", "Saved 2x Retina PNG snapshot (⌘S)"), MacAlertSeverity.Success),
                    "⌘S"),
                MacMenuItem.Action(
                    DemoStrings.T("导出全部 14 个页面…", "Export All 14 Pages…"),
                    () => LogAction(DemoStrings.T("已加入 14 页截图导出任务 (⇧⌘E)", "Queued 14-page snapshot export (⇧⌘E)")),
                    "⇧⌘E")
            }));

        menuBar.AddMenu(new MacMenuBarItem(
            DemoStrings.T("编辑", "Edit"),
            new[]
            {
                MacMenuItem.Action(DemoStrings.T("撤销", "Undo"), () => LogAction(DemoStrings.T("已执行撤销 (Cmd+Z)", "Undo action (⌘Z)")), "⌘Z"),
                MacMenuItem.Action(DemoStrings.T("重做", "Redo"), () => LogAction(DemoStrings.T("已执行重做 (Shift+Cmd+Z)", "Redo action (⇧⌘Z)")), "⇧⌘Z"),
                MacMenuItem.Separator(),
                MacMenuItem.Action(DemoStrings.T("剪切", "Cut"), () => LogAction(DemoStrings.T("已剪切选中内容 (Cmd+X)", "Cut selection (⌘X)")), "⌘X"),
                MacMenuItem.Action(DemoStrings.T("拷贝", "Copy"), () => LogAction(DemoStrings.T("已拷贝选中内容 (Cmd+C)", "Copied selection (⌘C)")), "⌘C"),
                MacMenuItem.Action(DemoStrings.T("粘贴", "Paste"), () => LogAction(DemoStrings.T("已从剪贴板粘贴 (Cmd+V)", "Pasted from clipboard (⌘V)")), "⌘V"),
                MacMenuItem.Separator(),
                MacMenuItem.Action(DemoStrings.T("全局搜索…", "Search Everything…"), () => ctx.OpenCommandPalette(), "⌘F", MacIconGlyph.Search)
            }));

        menuBar.AddMenu(new MacMenuBarItem(
            DemoStrings.T("显示", "View"),
            new[]
            {
                MacMenuItem.Action(
                    DemoStrings.T("切换液态玻璃风格", "Toggle Liquid Glass"),
                    () => ctx.Root.Theme = ctx.Root.Theme.WithStyle(ctx.Root.Theme.IsLiquidGlass ? MacVisualStyle.Classic : MacVisualStyle.LiquidGlass),
                    "⌘G",
                    MacIconGlyph.Sparkles,
                    isChecked: ctx.Root.Theme.IsLiquidGlass),
                MacMenuItem.Action(
                    DemoStrings.T("切换深色外观", "Toggle Dark Appearance"),
                    () => ctx.Root.Theme = ctx.Root.Theme.WithMode(ctx.Root.Theme.IsDark ? MacThemeMode.Light : MacThemeMode.Dark),
                    "⌘D",
                    MacIconGlyph.Moon,
                    isChecked: ctx.Root.Theme.IsDark),
                MacMenuItem.Separator(),
                MacMenuItem.Action(DemoStrings.T("打开外观与设置", "Open Appearance & Settings"), () => ctx.OpenDrawer(), "⌥⌘I", MacIconGlyph.Sliders),
                MacMenuItem.Submenu(
                    DemoStrings.T("强调色", "Accent Color"),
                    new[]
                    {
                        MacMenuItem.Action(DemoStrings.T("蓝色", "Blue"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Blue), icon: MacIconGlyph.Palette),
                        MacMenuItem.Action(DemoStrings.T("紫色", "Purple"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Purple), icon: MacIconGlyph.Palette),
                        MacMenuItem.Action(DemoStrings.T("粉色", "Pink"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Pink), icon: MacIconGlyph.Palette),
                        MacMenuItem.Action(DemoStrings.T("橙色", "Orange"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Orange), icon: MacIconGlyph.Palette),
                        MacMenuItem.Action(DemoStrings.T("绿色", "Green"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Green), icon: MacIconGlyph.Palette)
                    },
                    MacIconGlyph.Palette)
            }));

        menuBar.AddMenu(new MacMenuBarItem(
            DemoStrings.T("窗口", "Window"),
            new[]
            {
                MacMenuItem.Action(DemoStrings.T("最小化", "Minimize"), () => LogAction(DemoStrings.T("最小化窗口 (⌘M)", "Minimize window (⌘M)")), "⌘M"),
                MacMenuItem.Action(DemoStrings.T("缩放", "Zoom"), () => LogAction(DemoStrings.T("切换窗口缩放状态", "Toggle Zoom")), null),
                MacMenuItem.Separator(),
                MacMenuItem.Action(DemoStrings.T("表格与树列表", "Tables & Trees"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageDataGrid)),
                MacMenuItem.Action(DemoStrings.T("数据图表", "Charts"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageCharts)),
                MacMenuItem.Action(DemoStrings.T("工作区与消息", "Workspace & Chat"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageWorkspace)),
                MacMenuItem.Action(DemoStrings.T("布局与窗口", "Layouts & Window"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageLayouts))
            }));

        menuBar.AddMenu(new MacMenuBarItem(
            DemoStrings.T("帮助", "Help"),
            new[]
            {
                MacMenuItem.Action(DemoStrings.T("MacUI.Sharp 开发文档", "MacUI.Sharp Documentation"), () => LogAction(DemoStrings.T("已打开 MacUI.Sharp API 开发指南", "Opened MacUI.Sharp API Guide")), "⌘?", MacIconGlyph.Info),
                MacMenuItem.Action(DemoStrings.T("键盘快捷键速查", "Keyboard Shortcuts"), () => ctx.OpenCommandPalette(), "⇧⌘/", MacIconGlyph.Search)
            }));

        var menuBarFrame = new MacBorder(menuBar)
        {
            CornerRadius = new MacCornerRadius(8f),
            UseSquircle = true,
            BorderThickness = 1f
        };

        var menuBarCardBody = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
            menuBarFrame,
            new MacLabel(
                DemoStrings.T(
                    "任意菜单展开后，横向滑过「文件」「编辑」「显示」「窗口」「帮助」即可体验原生 macOS 无缝切换菜单栏。",
                    "Hover horizontally across File, Edit, View, Window, and Help while any menu is open for native macOS seamless menu switching."),
                MacTypographyRole.Caption1)
            {
                IsSecondary = true,
                WordWrap = true
            },
            commandLog);

        page.Add(new MacCard(
            DemoStrings.T("顶部菜单栏（MacMenuBar）", "Top Menu Bar (MacMenuBar)"),
            DemoStrings.T("经典顶部菜单栏，支持多级子菜单、勾选标记与快捷键显示", "Classic top menu bar with nested submenus, checkmarks & shortcut hints"))
        {
            Content = menuBarCardBody
        });

        // --- 2. Context Menus (Nested Submenus) | Popovers (Directional Beak) ---
        var ctxMenuBody = new MacStackPanel(MacOrientation.Vertical, 11f);
        ctxMenuBody.Add(new MacLabel(
            DemoStrings.T(
                "半透明圆角右键菜单，支持滑过展开子菜单、图标、勾选标记、快捷键提示与红色警示操作。",
                "Frosted rounded context menus with cascading submenus, icons, checkmarks, shortcut hints, and destructive actions."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        MacContextMenu BuildFinderContextMenu()
        {
            var menu = new MacContextMenu();
            menu.AddItem(
                DemoStrings.T("快速查看", "Quick Look"),
                () => LogAction(DemoStrings.T("通过右键菜单打开了快速查看 (Space)", "Quick Look opened via Context Menu (Space)")),
                "Space",
                MacIconGlyph.Search);
            menu.AddItem(
                DemoStrings.T("创建副本", "Duplicate"),
                () => LogAction(DemoStrings.T("已创建文件副本 (⌘D)", "Duplicated selected item (⌘D)")),
                "⌘D",
                MacIconGlyph.Layers);
            menu.AddSeparator();
            menu.AddItem(MacMenuItem.Submenu(
                DemoStrings.T("共享", "Share"),
                new[]
                {
                    MacMenuItem.Action(DemoStrings.T("隔空投送 AirDrop", "AirDrop"), () => LogAction(DemoStrings.T("已通过隔空投送共享", "Shared via AirDrop"), MacAlertSeverity.Success), icon: MacIconGlyph.Sparkles),
                    MacMenuItem.Action(DemoStrings.T("信息 Messages", "Messages"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageWorkspace), icon: MacIconGlyph.Bell),
                    MacMenuItem.Action(DemoStrings.T("拷贝深层链接", "Copy Deep Link"), () => LogAction(DemoStrings.T("已拷贝链接 studio://macui/menus", "Copied studio://macui/menus")), "⌥⌘C", MacIconGlyph.Check)
                },
                MacIconGlyph.Sparkles));
            menu.AddItem(MacMenuItem.Submenu(
                DemoStrings.T("分配访达标记", "Assign Finder Tag"),
                new[]
                {
                    MacMenuItem.Action(DemoStrings.T("蓝色 · 生产就绪", "Blue · Production"), () => LogAction(DemoStrings.T("已标记：蓝色 · 生产就绪", "Tagged Blue · Production")), isChecked: true),
                    MacMenuItem.Action(DemoStrings.T("紫色 · 设计评审", "Purple · Design Review"), () => LogAction(DemoStrings.T("已标记：紫色 · 设计评审", "Tagged Purple · Design Review"))),
                    MacMenuItem.Action(DemoStrings.T("绿色 · 验证通过", "Green · Verified"), () => LogAction(DemoStrings.T("已标记：绿色 · 验证通过", "Tagged Green · Verified"))),
                    MacMenuItem.Action(DemoStrings.T("红色 · 紧急待办", "Red · Urgent"), () => LogAction(DemoStrings.T("已标记：红色 · 紧急待办", "Tagged Red · Urgent")))
                },
                MacIconGlyph.Palette));
            menu.AddSeparator();
            menu.AddItem(
                DemoStrings.T("移到废纸篓", "Move to Trash"),
                () => LogAction(DemoStrings.T("已将项目移至废纸篓 (Cmd+Delete)", "Moved item to Trash (⌘⌫)"), MacAlertSeverity.Warning),
                "⌘⌫",
                MacIconGlyph.Close,
                isDestructive: true);
            return menu;
        }

        var ctxTriggerRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f);
        var openFinderMenuBtn = new MacPushButton(
            DemoStrings.T("打开访达上下文菜单", "Open Finder Context Menu"),
            MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Folder
        };
        openFinderMenuBtn.Clicked += () =>
            BuildFinderContextMenu().Show(ctx.Root.PopupLayer, openFinderMenuBtn.Bounds, MacPopupPlacement.BottomStart, 4f);

        var openQuickMenuBtn = new MacPushButton(
            DemoStrings.T("快捷操作菜单", "Open Quick Actions"),
            MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Settings
        };
        openQuickMenuBtn.Clicked += () =>
        {
            var quick = new MacContextMenu();
            quick.AddItem(
                DemoStrings.T("格式化当前文档", "Format Document"),
                () => LogAction(DemoStrings.T("已格式化文档排版 (Shift+Option+F)", "Formatted document (⇧⌥F)"), MacAlertSeverity.Success),
                "⇧⌥F",
                MacIconGlyph.Sparkles);
            quick.AddItem(
                DemoStrings.T("打开外观与设置", "Open Appearance & Settings"),
                () => ctx.OpenDrawer(
                    DemoStrings.T("外观与设置", "Appearance & Settings"),
                    DemoStrings.T("随时调整界面风格与动画效果", "Customize style and animations")),
                "⌥⌘I",
                MacIconGlyph.Layers);
            quick.AddItem(
                DemoStrings.T("已开启自动保存", "Auto-Save Enabled"),
                () => LogAction(DemoStrings.T("已切换自动保存状态", "Toggled Auto-Save")),
                isChecked: true);
            quick.AddSeparator();
            quick.AddItem(
                DemoStrings.T("清除本地缓存", "Clear Cache"),
                () => LogAction(DemoStrings.T("已清除本地缓存", "Cleared local cache"), MacAlertSeverity.Warning),
                isDestructive: true);
            quick.Show(ctx.Root.PopupLayer, openQuickMenuBtn.Bounds, MacPopupPlacement.BottomStart, 4f);
        };

        ctxTriggerRow.AddRange(openFinderMenuBtn, openQuickMenuBtn);
        ctxMenuBody.Add(ctxTriggerRow);

        // Popover Card
        var popBody = new MacStackPanel(MacOrientation.Vertical, 11f);
        popBody.Add(new MacLabel(
            DemoStrings.T(
                "带指向小尖角的毛玻璃气泡弹窗，空间不足时会自动换方向显示。",
                "Frosted popovers with a directional arrow that automatically flips near window edges."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        void ShowBeakPopover(MacElement anchor, MacPopupPlacement placement, string title)
        {
            var popSlider = new MacSlider(0, 100, 68);
            var popSwitch = new MacSwitch(true, DemoStrings.T("柔光边框", "Soft Highlight Edge"));
            popSwitch.SnapAnimation();

            MacPopover? popRef = null;
            var doneBtn = new MacPushButton(DemoStrings.T("完成", "Done"), MacButtonVariant.Primary, ControlSize.Small);
            doneBtn.Clicked += () =>
            {
                popRef?.Close();
                LogAction(DemoStrings.F("已保存弹窗设置（方向：{0}）", "Applied popover settings ({0})", placement), MacAlertSeverity.Success);
            };

            var content = new MacStackPanel(MacOrientation.Vertical, 10f)
                .WithWidth(242f)
                .AddRange(
                    new MacLabel(DemoStrings.T("背景模糊度", "Blur Strength"), MacTypographyRole.Caption1) { IsSecondary = true },
                    popSlider,
                    popSwitch,
                    doneBtn);

            popRef = new MacPopover(title, content)
            {
                Subtitle = DemoStrings.F("弹出方向 · {0}", "Placement · {0}", placement),
                Placement = placement,
                ShowArrow = true
            };
            popRef.Open(anchor);
        }

        var popBtnRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);
        var popBottom = new MacPushButton(DemoStrings.T("底部气泡", "Bottom Beak"), MacButtonVariant.Secondary, ControlSize.Regular);
        popBottom.Clicked += () => ShowBeakPopover(popBottom, MacPopupPlacement.BottomCenter, DemoStrings.T("显示效果", "Display Style"));

        var popTop = new MacPushButton(DemoStrings.T("顶部气泡", "Top Beak"), MacButtonVariant.Secondary, ControlSize.Regular);
        popTop.Clicked += () => ShowBeakPopover(popTop, MacPopupPlacement.TopCenter, DemoStrings.T("音频平衡设置", "Audio Balance"));

        var popRight = new MacPushButton(DemoStrings.T("右侧气泡", "Right Beak"), MacButtonVariant.Glass, ControlSize.Regular);
        popRight.Clicked += () => ShowBeakPopover(popRight, MacPopupPlacement.RightStart, DemoStrings.T("图层混合模式", "Layer Blend"));

        var popLeft = new MacPushButton(DemoStrings.T("左侧气泡", "Left Beak"), MacButtonVariant.Glass, ControlSize.Regular);
        popLeft.Clicked += () => ShowBeakPopover(popLeft, MacPopupPlacement.LeftStart, DemoStrings.T("快速筛选器", "Quick Filter"));

        popBtnRow.AddRange(popBottom, popTop, popRight, popLeft);
        popBody.Add(popBtnRow);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacContextMenu · 多级右键菜单", "MacContextMenu · Nested Submenus"),
                DemoStrings.T("支持悬停级联子菜单、勾选状态与警示红样式", "Cascading child menus, checkmarks & destructive styling"))
            { Content = ctxMenuBody },
            new MacCard(
                DemoStrings.T("MacPopover · 指向尖角气泡", "MacPopover · Directional Beak"),
                DemoStrings.T("内嵌实时交互控件的毛玻璃 NSPopover 卡片", "Frosted NSPopover cards hosting live interactive controls"))
            { Content = popBody }));

        // --- 3. Interactive MacPopup Showcase (Lightweight Frosted Floating Container) ---
        var popupStack = new MacStackPanel(MacOrientation.Vertical, 11f);
        popupStack.Add(new MacLabel(
            DemoStrings.T(
                "MacPopup 是轻巧的悬浮弹窗（不带尖角），支持点击空白处或按 Esc 自动关闭，适合用来做快捷设置面板。",
                "MacPopup is a clean floating surface without an arrow — click outside or press Esc to close it, great for mini settings."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        var popupStateLabel = new MacLabel(
            DemoStrings.T("弹窗状态：已关闭 — 点击下方按钮试试弹出快捷设置卡片。", "Popup State: Closed — click a button below to open a mini settings card."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var popupActionRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f);

        var openSettingsPopupBtn = new MacPushButton(
            DemoStrings.T("打开快速设置 MacPopup", "Open Quick Settings MacPopup"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sliders
        };

        var openTopPopupBtn = new MacPushButton(
            DemoStrings.T("上方弹出轻量 MacPopup", "Open Top MacPopup"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        {
            Icon = MacIconGlyph.Sparkles
        };

        void OpenMiniSettingsPopup(MacElement anchor, MacPopupPlacement placement)
        {
            var popup = new MacPopup
            {
                Placement = placement,
                Offset = 8f,
                LightDismiss = true,
                CloseOnEscape = true,
                Padding = new MacThickness(14f)
            };

            var headerRow = new MacGrid { ColumnSpacing = 8f };
            headerRow.Columns.Add(MacGridLength.Star(1f));
            headerRow.Columns.Add(MacGridLength.Auto);
            headerRow.Rows.Add(MacGridLength.Auto);
            headerRow.Add(
                new MacLabel(DemoStrings.T("快捷设置", "Quick Settings"), MacTypographyRole.Headline),
                0,
                0);
            headerRow.Add(new MacTag("MacPopup", MacTagColor.Accent, icon: MacIconGlyph.Sparkles), 0, 1);

            var trueToneSw = new MacSwitch(true, DemoStrings.T("原彩显示自适应", "True Tone Adaptation"), ControlSize.Small);
            trueToneSw.SnapAnimation();
            var spatialSw = new MacSwitch(true, DemoStrings.T("空间音频头部追踪", "Spatial Audio Tracking"), ControlSize.Small);
            spatialSw.SnapAnimation();

            var blurCaption = new MacLabel(
                DemoStrings.F("背景模糊度：{0}%", "Glass Blur: {0}%", 76),
                MacTypographyRole.Caption1)
            {
                IsSecondary = true
            };
            var blurSlider = new MacSlider(0d, 100d, 76d);
            blurSlider.ValueChanged += v =>
                blurCaption.Text = DemoStrings.F("背景模糊度：{0}%", "Glass Blur: {0}%", (int)Math.Round(v));

            var qualitySeg = new MacSegmentedControl(
                DemoStrings.T("标准", "Standard"),
                DemoStrings.T("高对比", "Vibrant"),
                DemoStrings.T("节能", "Eco"))
            {
                Size = ControlSize.Small,
                SelectedIndex = 1
            };
            qualitySeg.SnapAnimation();

            var closeBtn = new MacPushButton(DemoStrings.T("关闭", "Close"), MacButtonVariant.Secondary, ControlSize.Small);
            closeBtn.Clicked += () => popup.Close();

            var applyBtn = new MacPushButton(DemoStrings.T("应用并关闭", "Apply & Close"), MacButtonVariant.Primary, ControlSize.Small)
            {
                Icon = MacIconGlyph.Check
            };
            applyBtn.Clicked += () =>
            {
                popup.Close();
                LogAction(
                    DemoStrings.F(
                        "已保存 MacPopup 快捷设置（模糊 {0}% · 定位 {1}）",
                        "Saved MacPopup quick settings (Blur {0}% · {1})",
                        (int)Math.Round(blurSlider.Value),
                        placement),
                    MacAlertSeverity.Success);
            };

            var footerRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                HorizontalChildAlignment = MacHorizontalAlignment.End,
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(closeBtn, applyBtn);

            popup.Content = new MacStackPanel(MacOrientation.Vertical, 10f)
                .WithWidth(286f)
                .AddRange(
                    headerRow,
                    new MacDivider(),
                    trueToneSw,
                    spatialSw,
                    blurCaption,
                    blurSlider,
                    qualitySeg,
                    new MacDivider(),
                    footerRow);

            popup.Opened += () =>
                popupStateLabel.Text = DemoStrings.F(
                    "MacPopup 状态：已打开（锚定方向：{0} · 支持 Esc 或点击外部关闭）",
                    "MacPopup State: Open (Placement: {0} · LightDismiss & Escape enabled)",
                    popup.ResolvedPlacement);

            popup.Closed += () =>
                popupStateLabel.Text = DemoStrings.T(
                    "MacPopup 状态：已关闭 — 可再次点击按钮弹出微型设置卡片。",
                    "MacPopup State: Closed — click a launcher above to reopen.");

            popup.Open(anchor);
        }

        openSettingsPopupBtn.Clicked += () => OpenMiniSettingsPopup(openSettingsPopupBtn, MacPopupPlacement.BottomStart);
        openTopPopupBtn.Clicked += () => OpenMiniSettingsPopup(openTopPopupBtn, MacPopupPlacement.TopStart);

        popupActionRow.AddRange(openSettingsPopupBtn, openTopPopupBtn);
        popupStack.AddRange(popupActionRow, popupStateLabel);

        page.Add(new MacCard(
            DemoStrings.T("MacPopup · 轻量液态玻璃浮层容器", "MacPopup · Frosted Floating Container"),
            DemoStrings.T("点击按钮通过 popup.Open(anchor) 弹出内嵌设置卡片的毛玻璃悬浮浮层", "Opens a frosted MacPopup via popup.Open(anchor) hosting a live mini settings card & close controls"))
        {
            Content = popupStack
        });

        // --- 4. Spotlight Command Palette (⌘K) & Tooltips ---
        var spotlightStack = new MacStackPanel(MacOrientation.Vertical, 12f);

        var spotRow = new MacGrid { ColumnSpacing = 14f };
        spotRow.Columns.Add(MacGridLength.Auto);
        spotRow.Columns.Add(MacGridLength.Star(1f));
        spotRow.Rows.Add(MacGridLength.Auto);

        var openSpotBtn = new MacPushButton(
            DemoStrings.T("打开快捷搜索 (⌘K)", "Open Quick Search (⌘K)"),
            MacButtonVariant.Primary,
            ControlSize.Large)
        {
            Icon = MacIconGlyph.Search
        };
        openSpotBtn.Clicked += () => ctx.OpenCommandPalette();

        var spotHint = new MacLabel(
            DemoStrings.T(
                "居中弹出的毛玻璃搜索框，输入关键词就能快速跳转到 14 个页面或执行常用操作，支持键盘上下选择。",
                "Centered frosted search box — type to jump to any of the 14 pages or run quick actions with full keyboard navigation."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        };
        spotRow.Add(openSpotBtn, 0, 0);
        spotRow.Add(spotHint, 0, 1);

        var tooltipLabel = new MacLabel(
            DemoStrings.T("快捷键提示标签（MacTooltip）", "Shortcut Tooltips (MacTooltip)"),
            MacTypographyRole.Headline);
        var tooltipRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f).AddRange(
            new MacTooltip(DemoStrings.T("快捷搜索", "Quick Search"), "⌘K") { MinWidth = 154f },
            new MacTooltip(DemoStrings.T("深色模式", "Dark Mode"), "⌘D") { MinWidth = 140f },
            new MacTooltip(DemoStrings.T("液态玻璃", "Liquid Glass"), "⌘G") { MinWidth = 144f },
            new MacTooltip(DemoStrings.T("导出高清图", "Export Retina"), "⇧⌘E") { MinWidth = 158f },
            new MacTooltip(DemoStrings.T("外观设置", "Settings"), "⌘I") { MinWidth = 144f });

        spotlightStack.AddRange(spotRow, new MacDivider(), tooltipLabel, tooltipRow);

        page.Add(new MacCard(
            DemoStrings.T("快捷搜索 (⌘K) 与提示标签", "Quick Search (⌘K) & Tooltips"),
            DemoStrings.T("全局快捷搜索面板与 macOS 风格快捷键提示胶囊", "Global quick search palette and macOS-style shortcut tooltips"))
        {
            Content = spotlightStack
        });

        return page;
    }
}
