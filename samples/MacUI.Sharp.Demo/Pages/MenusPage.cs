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
            DemoStrings.T("菜单、弹出层与聚光灯", "Menus, Popovers, Popups & Spotlight"),
            DemoStrings.T(
                "原生 macOS 顶部菜单栏与滑过无缝切换、毛玻璃多级上下文菜单、带指向尖角的 Popover 气泡、轻量液态玻璃 MacPopup 浮层、Cmd+K 聚光灯指令面板与快捷键提示胶囊。",
                "Native macOS top menu bar with hover-while-open traversal, frosted cascading context menus, directional beak popovers, lightweight frosted MacPopup containers, ⌘K Spotlight command palette, and tooltips.")));

        var commandLog = new MacLabel(
            DemoStrings.T("点击下方任意菜单栏项、上下文菜单按钮、Popover 锚点、MacPopup 或聚光灯按钮体验交互。", "Click any menu bar header, context menu trigger, popover anchor, MacPopup, or Spotlight launcher below."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void LogAction(string description, MacAlertSeverity severity = MacAlertSeverity.Info)
        {
            commandLog.Text = DemoStrings.F("最近执行指令：{0}", "Last Command: {0}", description);
            ctx.ToastManager.Show(description, severity, 2.5);
        }

        // --- 1. Live Embedded macOS Menu Bar (App / File / Edit / View / Window / Help) ---
        var menuBar = new MacMenuBar { PopupLayer = ctx.Root.PopupLayer };

        menuBar.AddMenu(new MacMenuBarItem(
            "MacUI.Sharp",
            new[]
            {
                MacMenuItem.Action(
                    DemoStrings.T("关于 MacUI.Sharp 工作台", "About MacUI.Sharp Studio"),
                    () => ctx.ShowDemoAlert(),
                    icon: MacIconGlyph.Sparkles),
                MacMenuItem.Separator(),
                MacMenuItem.Action(
                    DemoStrings.T("偏好设置…", "Settings…"),
                    () => ctx.ShowDemoSheet(),
                    "⌘,",
                    MacIconGlyph.Settings),
                MacMenuItem.Action(
                    DemoStrings.T("聚光灯快捷指令…", "Spotlight Commands…"),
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
                    DemoStrings.T("恢复工作台默认设置", "Reset Studio Defaults"),
                    () => ctx.ShowDestructiveAlert(),
                    isDestructive: true)
            },
            isAppMenu: true));

        menuBar.AddMenu(new MacMenuBarItem(
            DemoStrings.T("文件", "File"),
            new[]
            {
                MacMenuItem.Action(
                    DemoStrings.T("新建工作台画布", "New Studio Canvas"),
                    () => LogAction(DemoStrings.T("已新建工作台画布 (Cmd+N)", "Created new Studio Canvas (⌘N)"), MacAlertSeverity.Success),
                    "⌘N",
                    MacIconGlyph.Plus),
                MacMenuItem.Action(
                    DemoStrings.T("打开 Xcode 工作区…", "Open Workspace…"),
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
                    DemoStrings.T("保存视网膜快照", "Save Snapshot"),
                    () => LogAction(DemoStrings.T("已保存 2x 视网膜 PNG 快照 (Cmd+S)", "Saved 2x Retina PNG snapshot (⌘S)"), MacAlertSeverity.Success),
                    "⌘S"),
                MacMenuItem.Action(
                    DemoStrings.T("导出全部 13 个展示页…", "Export All 13 Pages…"),
                    () => LogAction(DemoStrings.T("已加入 13 页全景导出队列 (Shift+Cmd+E)", "Queued panoramic 13-page export (⇧⌘E)")),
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
                MacMenuItem.Action(DemoStrings.T("在工作台中查找…", "Find in Workspace…"), () => ctx.OpenCommandPalette(), "⌘F", MacIconGlyph.Search)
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
                MacMenuItem.Action(DemoStrings.T("打开检查器抽屉", "Open Inspector Drawer"), () => ctx.OpenDrawer(), "⌥⌘I", MacIconGlyph.Sliders),
                MacMenuItem.Submenu(
                    DemoStrings.T("系统强调色", "Accent Color"),
                    new[]
                    {
                        MacMenuItem.Action(DemoStrings.T("苹果蓝", "Apple Blue"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Blue), icon: MacIconGlyph.Palette),
                        MacMenuItem.Action(DemoStrings.T("优雅紫", "Purple"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Purple), icon: MacIconGlyph.Palette),
                        MacMenuItem.Action(DemoStrings.T("樱花粉", "Pink"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Pink), icon: MacIconGlyph.Palette),
                        MacMenuItem.Action(DemoStrings.T("活力橙", "Orange"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Orange), icon: MacIconGlyph.Palette),
                        MacMenuItem.Action(DemoStrings.T("翡翠绿", "Green"), () => ctx.Root.Theme = ctx.Root.Theme.WithAccent(MacAccentColor.Green), icon: MacIconGlyph.Palette)
                    },
                    MacIconGlyph.Palette)
            }));

        menuBar.AddMenu(new MacMenuBarItem(
            DemoStrings.T("窗口", "Window"),
            new[]
            {
                MacMenuItem.Action(DemoStrings.T("最小化", "Minimize"), () => LogAction(DemoStrings.T("最小化窗口 (Cmd+M)", "Minimize window (⌘M)")), "⌘M"),
                MacMenuItem.Action(DemoStrings.T("缩放", "Zoom"), () => LogAction(DemoStrings.T("切换窗口缩放状态", "Toggle Zoom")), null),
                MacMenuItem.Separator(),
                MacMenuItem.Action(DemoStrings.T("虚拟表格与百万列表", "DataGrid & Virtualization"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageDataGrid)),
                MacMenuItem.Action(DemoStrings.T("健康与活动原生图表", "Health & Activity Charts"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageCharts)),
                MacMenuItem.Action(DemoStrings.T("Xcode 停靠工作区", "Xcode Dock Workspace"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageWorkspace)),
                MacMenuItem.Action(DemoStrings.T("布局容器与窗口外观", "Layouts & Window Chrome"), () => ctx.NavigateToPage(ShowcaseWindowFactory.PageLayouts))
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
            DemoStrings.T("MacMenuBar · 原生 macOS 应用菜单栏", "MacMenuBar · Native macOS Application Menu Bar"),
            DemoStrings.T("28 DIP 半透明顶部菜单栏，支持多级子菜单、勾选状态与 Command 快捷键提示", "28 DIP translucent bar with nested submenus, checkmarks & ⌘ shortcut hints"))
        {
            Content = menuBarCardBody
        });

        // --- 2. Context Menus (Nested Submenus) | Popovers (Directional Beak) ---
        var ctxMenuBody = new MacStackPanel(MacOrientation.Vertical, 11f);
        ctxMenuBody.Add(new MacLabel(
            DemoStrings.T(
                "毛玻璃 Squircle 上下文菜单，支持悬停展开多级子菜单、SF 图标、勾选标记、快捷键提示与警示红操作项。",
                "Frosted Squircle context menus with hover-activated cascading submenus, SF-style icons, checkmarks, ⌘ keycaps, and destructive red actions."),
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
                DemoStrings.T("复制资源副本", "Duplicate Asset"),
                () => LogAction(DemoStrings.T("已创建工作台资源副本 (Cmd+D)", "Duplicated selected studio asset (⌘D)")),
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
                DemoStrings.T("检查视觉树", "Inspect Visual Tree"),
                () => ctx.OpenDrawer(
                    DemoStrings.T("视觉树检查器", "Visual Tree"),
                    DemoStrings.T("实时检视当前保留模式视觉树", "Inspecting active retained tree")),
                "⌥⌘I",
                MacIconGlyph.Layers);
            quick.AddItem(
                DemoStrings.T("已开启自动保存", "Auto-Save Enabled"),
                () => LogAction(DemoStrings.T("已切换自动保存状态", "Toggled Auto-Save")),
                isChecked: true);
            quick.AddSeparator();
            quick.AddItem(
                DemoStrings.T("清除着色器缓存", "Clear Cache"),
                () => LogAction(DemoStrings.T("已清除字形与着色器缓存", "Cleared glyph & shader cache"), MacAlertSeverity.Warning),
                isDestructive: true);
            quick.Show(ctx.Root.PopupLayer, openQuickMenuBtn.Bounds, MacPopupPlacement.BottomStart, 4f);
        };

        ctxTriggerRow.AddRange(openFinderMenuBtn, openQuickMenuBtn);
        ctxMenuBody.Add(ctxTriggerRow);

        // Popover Card
        var popBody = new MacStackPanel(MacOrientation.Vertical, 11f);
        popBody.Add(new MacLabel(
            DemoStrings.T(
                "NSPopover 风格液态玻璃气泡，配备指向锚点的三角尖角，并在触及窗口边缘时自动翻转定位。",
                "NSPopover frosted Liquid Glass bubbles with directional beaks aimed cleanly at their anchor and automatic viewport-edge flipping."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        void ShowBeakPopover(MacElement anchor, MacPopupPlacement placement, string title)
        {
            var popSlider = new MacSlider(0, 100, 68);
            var popSwitch = new MacSwitch(true, DemoStrings.T("折射高光边框", "Refractive Specular Rim"));
            popSwitch.SnapAnimation();

            MacPopover? popRef = null;
            var doneBtn = new MacPushButton(DemoStrings.T("完成", "Done"), MacButtonVariant.Primary, ControlSize.Small);
            doneBtn.Clicked += () =>
            {
                popRef?.Close();
                LogAction(DemoStrings.F("已应用 Popover 参数（定位：{0}）", "Applied popover configuration ({0})", placement), MacAlertSeverity.Success);
            };

            var content = new MacStackPanel(MacOrientation.Vertical, 10f)
                .WithWidth(242f)
                .AddRange(
                    new MacLabel(DemoStrings.T("背景模糊强度", "Blur Intensity"), MacTypographyRole.Caption1) { IsSecondary = true },
                    popSlider,
                    popSwitch,
                    doneBtn);

            popRef = new MacPopover(title, content)
            {
                Subtitle = DemoStrings.F("尖角方向 · {0}", "Beak Placement · {0}", placement),
                Placement = placement,
                ShowArrow = true
            };
            popRef.Open(anchor);
        }

        var popBtnRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);
        var popBottom = new MacPushButton(DemoStrings.T("底部气泡", "Bottom Beak"), MacButtonVariant.Secondary, ControlSize.Regular);
        popBottom.Clicked += () => ShowBeakPopover(popBottom, MacPopupPlacement.BottomCenter, DemoStrings.T("显示光学参数", "Display Optics"));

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
                "MacPopup 是轻量级托管毛玻璃浮层容器（无尖角），拥有 Squircle 圆角、顶部折射高光线、多层柔和阴影，支持点击外部自动关闭（LightDismiss）与 Esc 键关闭。",
                "MacPopup is a lightweight managed frosted floating surface (beak-free) featuring Squircle corners, top specular rim light, multi-layer elevation shadow, light-dismiss, and Escape closing."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        });

        var popupStateLabel = new MacLabel(
            DemoStrings.T("MacPopup 状态：已关闭 — 点击下方按钮通过 popup.Open(anchor) 弹出微型设置卡片。", "MacPopup State: Closed — click a launcher below to open via popup.Open(anchor)."),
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
                new MacLabel(DemoStrings.T("控制中心快速设置", "Quick Studio Settings"), MacTypographyRole.Headline),
                0,
                0);
            headerRow.Add(new MacTag("MacPopup", MacTagColor.Accent, icon: MacIconGlyph.Sparkles), 0, 1);

            var trueToneSw = new MacSwitch(true, DemoStrings.T("原彩显示自适应", "True Tone Adaptation"), ControlSize.Small);
            trueToneSw.SnapAnimation();
            var spatialSw = new MacSwitch(true, DemoStrings.T("空间音频头部追踪", "Spatial Audio Tracking"), ControlSize.Small);
            spatialSw.SnapAnimation();

            var blurCaption = new MacLabel(
                DemoStrings.F("液态玻璃折射模糊：{0}%", "Liquid Glass Blur: {0}%", 76),
                MacTypographyRole.Caption1)
            {
                IsSecondary = true
            };
            var blurSlider = new MacSlider(0d, 100d, 76d);
            blurSlider.ValueChanged += v =>
                blurCaption.Text = DemoStrings.F("液态玻璃折射模糊：{0}%", "Liquid Glass Blur: {0}%", (int)Math.Round(v));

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
            DemoStrings.T("启动聚光灯指令面板 (Cmd+K)", "Launch Spotlight Command Palette (⌘K)"),
            MacButtonVariant.Primary,
            ControlSize.Large)
        {
            Icon = MacIconGlyph.Search
        };
        openSpotBtn.Clicked += () => ctx.OpenCommandPalette();

        var spotHint = new MacLabel(
            DemoStrings.T(
                "600px 毛玻璃液态玻璃聚光灯搜索框，支持实时模糊匹配、分类胶囊标签、方向键导航与即时执行全部 13 页跳转及工作台指令。",
                "600px frosted Liquid Glass Spotlight launcher with live fuzzy filtering, category pills, keyboard arrow navigation & instant execution."),
            MacTypographyRole.Subheadline)
        {
            IsSecondary = true,
            WordWrap = true
        };
        spotRow.Add(openSpotBtn, 0, 0);
        spotRow.Add(spotHint, 0, 1);

        var tooltipLabel = new MacLabel(
            DemoStrings.T("MacTooltip · 原生 macOS 暗玻璃快捷键提示胶囊", "MacTooltip · Authentic macOS Dark Glass Keycap Tooltips"),
            MacTypographyRole.Headline);
        var tooltipRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f).AddRange(
            new MacTooltip(DemoStrings.T("聚光灯搜索", "Spotlight Search"), "⌘K") { MinWidth = 154f },
            new MacTooltip(DemoStrings.T("深色外观", "Toggle Dark"), "⌘D") { MinWidth = 140f },
            new MacTooltip(DemoStrings.T("液态玻璃", "Liquid Glass"), "⌘G") { MinWidth = 144f },
            new MacTooltip(DemoStrings.T("导出高清图", "Export Retina"), "⇧⌘E") { MinWidth = 158f },
            new MacTooltip(DemoStrings.T("检查器", "Inspector"), "⌘I") { MinWidth = 144f });

        spotlightStack.AddRange(spotRow, new MacDivider(), tooltipLabel, tooltipRow);

        page.Add(new MacCard(
            DemoStrings.T("MacCommandPalette (Cmd+K) 与 MacTooltip 提示胶囊", "MacCommandPalette (⌘K) & MacTooltip Showcase"),
            DemoStrings.T("全局聚光灯快捷指令面板与原生 macOS 快捷键提示气泡", "Global Spotlight command launcher and native macOS shortcut tooltip pills"))
        {
            Content = spotlightStack
        });

        return page;
    }
}
