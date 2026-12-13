using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 2: Complete Apple Button &amp; Toggle Gallery covering all 17 interactive button, stepper,
/// switch, checkbox, radio, and segmented controls with full bilingual support.
/// </summary>
public static class ButtonsPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("按钮与开关", "Buttons & Toggles"),
            DemoStrings.T(
                "完整呈现 Apple macOS 按钮样式、控件尺寸、工具栏图标、拆分与下拉按钮、按住连发、步进器、切换组、弹簧开关、复选框、单选框与分段控制器。",
                "Every Apple macOS button variant, control size, toolbar icon action, split/dropdown button, hold-to-repeat trigger, stepper, toggle group, switch, checkbox, radio, and segmented control.")));

        int clickCount = 0;
        var feedback = new MacLabel(
            DemoStrings.T("点击下方任意按钮，实时查看交互状态反馈。", "Interact with any button below to see live state updates."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        // --- 1. Push Buttons (All 5 Variants + All 4 ControlSizes) ---
        var pushStack = new MacStackPanel(MacOrientation.Vertical, 12f);

        MacPushButton MakeBtn(string label, MacButtonVariant variant, MacIconGlyph icon = MacIconGlyph.None, ControlSize size = ControlSize.Regular)
        {
            var btn = new MacPushButton(label, variant, size) { Icon = icon };
            btn.Clicked += () =>
            {
                clickCount++;
                feedback.Text = DemoStrings.F(
                    "已点击「{0}」（{1}，{2}）· 累计触发 {3} 次",
                    "Clicked \"{0}\" ({1}, {2}) · total activations: {3}",
                    label,
                    variant,
                    size,
                    clickCount);
            };
            return btn;
        }

        var variantRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f).AddRange(
            MakeBtn(DemoStrings.T("主按钮", "Primary"), MacButtonVariant.Primary, MacIconGlyph.Check),
            MakeBtn(DemoStrings.T("次按钮", "Secondary"), MacButtonVariant.Secondary, MacIconGlyph.Settings),
            MakeBtn(DemoStrings.T("警示操作", "Destructive"), MacButtonVariant.Destructive, MacIconGlyph.Warning),
            MakeBtn(DemoStrings.T("液态玻璃", "Glass"), MacButtonVariant.Glass, MacIconGlyph.Sparkles),
            MakeBtn(DemoStrings.T("无边框", "Borderless"), MacButtonVariant.Borderless, MacIconGlyph.Info),
            MakeBtn(DemoStrings.T("已禁用", "Disabled"), MacButtonVariant.Primary).WithEnabled(false));

        var sizeRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f).AddRange(
            MakeBtn(DemoStrings.T("大号 Large", "Large"), MacButtonVariant.Primary, MacIconGlyph.Sparkles, ControlSize.Large),
            MakeBtn(DemoStrings.T("常规 Regular", "Regular"), MacButtonVariant.Primary, size: ControlSize.Regular),
            MakeBtn(DemoStrings.T("小号 Small", "Small"), MacButtonVariant.Secondary, size: ControlSize.Small),
            MakeBtn(DemoStrings.T("迷你 Mini", "Mini"), MacButtonVariant.Secondary, size: ControlSize.Mini));

        pushStack.AddRange(variantRow, sizeRow, feedback);
        page.Add(new MacCard(
            DemoStrings.T("MacPushButton · 5 种样式与 4 种尺寸", "MacPushButton · 5 Variants & 4 Control Sizes"),
            DemoStrings.T("苹果蓝渐变主按钮、柔和斜角次按钮、警示红、液态玻璃与无边框按钮", "Primary gradient, secondary bevel, destructive red, Liquid Glass & borderless"))
        {
            Content = pushStack
        });

        // --- 2. Navigation, Icon, Help, Disclosure, Hyperlink & Float Buttons ---
        var navStack = new MacStackPanel(MacOrientation.Vertical, 12f);

        var iconStrip = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f);
        var ic1 = new MacIconButton(
            MacIconGlyph.Search,
            ControlSize.Regular,
            isCircular: false,
            showBackground: false,
            tooltipText: DemoStrings.T("搜索", "Search"));
        var ic2 = new MacIconButton(
            MacIconGlyph.Settings,
            ControlSize.Regular,
            isCircular: false,
            showBackground: true,
            tooltipText: DemoStrings.T("设置", "Settings"));
        var ic3 = new MacIconButton(
            MacIconGlyph.Sparkles,
            ControlSize.Regular,
            isCircular: true,
            showBackground: true,
            tooltipText: DemoStrings.T("材质效果", "Effects"))
        {
            IconColor = MacColor.FromHex("#007AFF")
        };
        var ic4 = new MacIconButton(
            MacIconGlyph.Bell,
            ControlSize.Large,
            isCircular: true,
            showBackground: true,
            tooltipText: DemoStrings.T("通知提醒", "Alerts"));
        ic1.Clicked += () => ctx.OpenCommandPalette();
        ic2.Clicked += () => ctx.OpenDrawer();
        ic3.Clicked += () => ctx.ToastManager.Show(
            DemoStrings.T("已触发圆形强调色 MacIconButton。", "Triggered circular accent MacIconButton."),
            MacAlertSeverity.Info,
            2.2);
        ic4.Clicked += () => ctx.ToastManager.Success(
            DemoStrings.T("系统通知提醒已启用。", "Notifications are enabled."));

        var backPlain = new MacBackButton(DemoStrings.T("工作台", "Studio"));
        backPlain.Clicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageOverview);

        var backBg = new MacBackButton(DemoStrings.T("返回", "Back"), ControlSize.Regular) { ShowBackground = true };
        backBg.Clicked += () => feedback.Text = DemoStrings.T(
            "已点击带胶囊底色的 MacBackButton。",
            "Clicked MacBackButton (with capsule background).");

        var helpReg = new MacHelpButton(ControlSize.Regular);
        helpReg.Clicked += () => ctx.ToastManager.Show(
            DemoStrings.T("macOS 帮助（?）：任意页面按下 Cmd+K 即可唤出聚光灯指令面板。", "macOS Help (?): Press ⌘K anywhere to open Spotlight."),
            MacAlertSeverity.Info,
            3.0);
        var helpSmall = new MacHelpButton(ControlSize.Small);
        helpSmall.Clicked += () => feedback.Text = DemoStrings.T(
            "已点击紧凑型 MacHelpButton。",
            "Clicked compact MacHelpButton.");

        var disclosureState = new MacLabel(DemoStrings.T("已收起", "Collapsed"), MacTypographyRole.Caption1) { IsSecondary = true };
        var discTriangle = new MacDisclosureButton(isExpanded: true, showCircularBezel: false);
        discTriangle.SnapAnimation();
        var discBezel = new MacDisclosureButton(isExpanded: false, showCircularBezel: true);
        discBezel.SnapAnimation();
        discTriangle.ExpandedChanged += exp => disclosureState.Text = exp
            ? DemoStrings.T("三角箭头已展开", "Triangle Expanded")
            : DemoStrings.T("三角箭头已收起", "Triangle Collapsed");
        discBezel.ExpandedChanged += exp => disclosureState.Text = exp
            ? DemoStrings.T("圆形按钮已展开", "Circular Expanded")
            : DemoStrings.T("圆形按钮已收起", "Circular Collapsed");

        iconStrip.AddRange(ic1, ic2, ic3, ic4, backPlain, backBg, helpReg, helpSmall, discTriangle, discBezel, disclosureState);

        var linkFloatRow = new MacWrapPanel(MacOrientation.Horizontal, 16f, 8f);
        var linkHover = new MacHyperlinkButton(
            DemoStrings.T("Apple 人机界面指南 (HIG)", "Apple Human Interface Guidelines"),
            "https://developer.apple.com/design/human-interface-guidelines");
        linkHover.Navigated += uri => ctx.ToastManager.Show(
            DemoStrings.F("已触发超链接跳转 -> {0}", "Navigated hyperlink -> {0}", uri ?? string.Empty),
            MacAlertSeverity.Info,
            2.5);

        var linkAlways = new MacHyperlinkButton(
            DemoStrings.T("MacUI.Sharp 版本发布说明", "MacUI.Sharp Release Notes"),
            "https://macui.dev/releases")
        {
            AlwaysShowUnderline = true
        };
        linkAlways.Navigated += uri => feedback.Text = DemoStrings.F("已打开链接：{0}", "Opened {0}", uri ?? string.Empty);

        var linkVisited = new MacHyperlinkButton(
            DemoStrings.T("已访问的开发者文档", "Visited Documentation Link"),
            "https://macui.dev/docs")
        {
            IsVisited = true
        };
        linkVisited.Navigated += uri => feedback.Text = DemoStrings.F("再次访问：{0}", "Revisited {0}", uri ?? string.Empty);

        var floatGlass = new MacFloatButton(
            MacIconGlyph.Sparkles,
            label: DemoStrings.T("快速撰写", "Quick Compose"),
            diameter: 38f,
            useAccent: false)
        {
            BadgeText = "3"
        };
        floatGlass.Clicked += () => ctx.ToastManager.Show(
            DemoStrings.T("已点击毛玻璃悬浮胶囊 MacFloatButton！", "Clicked frosted MacFloatButton pill!"),
            MacAlertSeverity.Info,
            2.4);

        var floatFab = new MacFloatButton(MacIconGlyph.Plus, diameter: 42f, useAccent: true);
        floatFab.Clicked += () => ctx.ToastManager.Success(
            DemoStrings.T("已通过强调色悬浮按钮新建工作台文档。", "Created new studio document via accent FAB."));

        linkFloatRow.AddRange(linkHover, linkAlways, linkVisited, floatGlass, floatFab);

        navStack.AddRange(iconStrip, new MacDivider(), linkFloatRow);
        page.Add(new MacCard(
            DemoStrings.T("图标、返回、帮助、展开箭头、超链接与悬浮按钮", "Icon, Navigation, Help, Disclosure, Hyperlink & Float Buttons"),
            DemoStrings.T("macOS 工具栏操作图标、圆形帮助按钮、弹簧展开指示器与悬浮操作按钮", "macOS toolbar actions, circular help bezel, spring disclosure chevrons & floating action buttons"))
        {
            Content = navStack
        });

        // --- 3. Split, DropDown, Repeat & Stepper ---
        var compoundBody = new MacStackPanel(MacOrientation.Vertical, 12f);

        var compoundRow = new MacWrapPanel(MacOrientation.Horizontal, 12f, 10f);

        var splitPrimary = new MacSplitButton(
            DemoStrings.T("构建并运行", "Build & Run"),
            MacIconGlyph.Sparkles,
            MacButtonVariant.Primary,
            ControlSize.Regular);
        splitPrimary.PrimaryClicked += () => ctx.ToastManager.Success(
            DemoStrings.T("正在以 Release 配置构建 MacUI.Sharp Studio…", "Building MacUI.Sharp Studio (Release)…"));
        splitPrimary.DropDownClicked += () =>
        {
            var menu = new MacContextMenu();
            menu.AddItem(
                DemoStrings.T("调试构建 (Debug)", "Build Debug"),
                () => ctx.ToastManager.Show(DemoStrings.T("已选择调试构建 (Debug)", "Selected Build Debug"), MacAlertSeverity.Info, 2.2),
                "⌘B",
                MacIconGlyph.Settings);
            menu.AddItem(
                DemoStrings.T("发布构建 (Release)", "Build Release"),
                () => ctx.ToastManager.Show(DemoStrings.T("已选择发布构建 (Release)", "Selected Build Release"), MacAlertSeverity.Success, 2.2),
                "⇧⌘B",
                MacIconGlyph.Check,
                isChecked: true);
            menu.AddSeparator();
            menu.AddItem(
                DemoStrings.T("清理全部构建目标", "Clean All Targets"),
                () => ctx.ToastManager.Warning(DemoStrings.T("已清理 bin/ 与 obj/ 构建目录。", "Cleaned bin/ and obj/ directories.")),
                "⇧⌘K",
                isDestructive: true);
            menu.Show(ctx.Root.PopupLayer, splitPrimary.Bounds, MacPopupPlacement.BottomStart, 4f);
        };

        var splitSecondary = new MacSplitButton(
            DemoStrings.T("导出 PNG", "Export PNG"),
            MacIconGlyph.Layers,
            MacButtonVariant.Secondary,
            ControlSize.Regular);
        splitSecondary.PrimaryClicked += () => feedback.Text = DemoStrings.T(
            "已导出 2x 视网膜 PNG 快照。",
            "Exported 2x Retina PNG snapshot.");
        splitSecondary.DropDownClicked += () =>
        {
            var menu = new MacContextMenu();
            menu.AddItem(
                DemoStrings.T("导出 1x 标准分辨率", "Export 1x Standard"),
                () => feedback.Text = DemoStrings.T("已导出 1x 标准 PNG。", "Exported 1x PNG."));
            menu.AddItem(
                DemoStrings.T("导出 2x 视网膜高清", "Export 2x Retina"),
                () => feedback.Text = DemoStrings.T("已导出 2x 视网膜 PNG。", "Exported 2x Retina PNG."),
                isChecked: true);
            menu.AddItem(
                DemoStrings.T("导出 SVG 矢量图", "Export SVG Vector"),
                () => feedback.Text = DemoStrings.T("已导出 SVG 矢量快照。", "Exported SVG vector snapshot."));
            menu.Show(ctx.Root.PopupLayer, splitSecondary.Bounds, MacPopupPlacement.BottomStart, 4f);
        };

        var dropBtn = new MacDropDownButton(
            DemoStrings.T("共享预设", "Share Preset"),
            MacIconGlyph.Folder,
            ControlSize.Regular);
        dropBtn.Clicked += () =>
        {
            var menu = new MacContextMenu();
            menu.AddItem(
                DemoStrings.T("隔空投送至 MacBook Pro", "AirDrop to MacBook Pro"),
                () => ctx.ToastManager.Show(DemoStrings.T("已通过隔空投送发送。", "Sent via AirDrop."), MacAlertSeverity.Info, 2.2),
                icon: MacIconGlyph.Sparkles);
            menu.AddItem(
                DemoStrings.T("复制主题 JSON", "Copy JSON Theme"),
                () => ctx.ToastManager.Success(DemoStrings.T("已将主题 JSON 复制到剪贴板。", "Theme JSON copied to clipboard.")),
                "⌘C",
                MacIconGlyph.Check);
            menu.Show(ctx.Root.PopupLayer, dropBtn.Bounds, MacPopupPlacement.BottomStart, 4f);
        };

        int repeatTicks = 12;
        var repeatReadout = new MacLabel(
            DemoStrings.F("连发计数：{0}", "Repeat Count: {0}", repeatTicks),
            MacTypographyRole.Callout);
        var repeatBtn = new MacRepeatButton(
            DemoStrings.T("按住连加 +1", "Hold to Boost +1"),
            MacIconGlyph.Plus,
            initialDelayMs: 320,
            repeatIntervalMs: 70);
        repeatBtn.Clicked += () =>
        {
            repeatTicks++;
            repeatReadout.Text = DemoStrings.F("连发计数：{0}", "Repeat Count: {0}", repeatTicks);
        };

        var stepperReadout = new MacLabel(
            DemoStrings.F("步进值：{0}", "Stepper: {0}", 24),
            MacTypographyRole.Callout);
        var stepper = new MacStepper(value: 24d, minimum: 0d, maximum: 100d, step: 2d) { WrapAround = true };
        stepper.ValueChanged += v => stepperReadout.Text = DemoStrings.F("步进值：{0}", "Stepper: {0}", (int)v);

        var smallStepper = new MacStepper(value: 5d, minimum: 1d, maximum: 10d, step: 1d, controlSize: ControlSize.Small);
        smallStepper.ValueChanged += v => feedback.Text = DemoStrings.F(
            "紧凑型步进器当前值：{0}",
            "Compact stepper value: {0}",
            (int)v);

        compoundRow.AddRange(splitPrimary, splitSecondary, dropBtn, repeatBtn, repeatReadout, stepper, stepperReadout, smallStepper);
        compoundBody.Add(compoundRow);
        page.Add(new MacCard(
            DemoStrings.T("拆分按钮、下拉菜单按钮、连发按钮与步进器", "Split, DropDown, Repeat & Stepper Controls"),
            DemoStrings.T("双区域 MacSplitButton、菜单锚定 MacDropDownButton、按住连发 MacRepeatButton 与 NSStepper", "Dual-zone MacSplitButton, menu-anchored MacDropDownButton, hold-to-repeat MacRepeatButton & NSStepper"))
        {
            Content = compoundBody
        });

        // --- 4. Toggle Buttons & Toggle Button Groups ---
        var toggleBody = new MacStackPanel(MacOrientation.Vertical, 12f);

        var toggleStrip = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f);
        var tbPin = new MacToggleButton(DemoStrings.T("固定检查器", "Pin Inspector"), MacIconGlyph.Layers, isChecked: true);
        var tbGrid = new MacToggleButton(DemoStrings.T("对齐网格", "Snap Grid"), MacIconGlyph.Overview, isChecked: false);
        var tbLock = new MacToggleButton(DemoStrings.T("锁定比例", "Lock Aspect"), MacIconGlyph.Shield, isChecked: true);
        tbPin.CheckedChanged += c => feedback.Text = DemoStrings.F(
            "固定检查器：{0}",
            "Pin Inspector: {0}",
            c ? DemoStrings.T("开启", "On") : DemoStrings.T("关闭", "Off"));
        tbGrid.CheckedChanged += c => feedback.Text = DemoStrings.F(
            "对齐网格：{0}",
            "Snap Grid: {0}",
            c ? DemoStrings.T("开启", "On") : DemoStrings.T("关闭", "Off"));
        tbLock.CheckedChanged += c => feedback.Text = DemoStrings.F(
            "锁定比例：{0}",
            "Lock Aspect: {0}",
            c ? DemoStrings.T("开启", "On") : DemoStrings.T("关闭", "Off"));
        toggleStrip.AddRange(tbPin, tbGrid, tbLock);

        var groupsRow = new MacWrapPanel(MacOrientation.Horizontal, 16f, 8f);

        var singleGroup = new MacToggleButtonGroup(allowMultipleSelection: false)
            .AddOption("left", DemoStrings.T("左对齐", "Left"))
            .AddOption("center", DemoStrings.T("居中", "Center"))
            .AddOption("right", DemoStrings.T("右对齐", "Right"))
            .AddOption("justify", DemoStrings.T("两端对齐", "Justify"));
        singleGroup.Select("center");
        singleGroup.SelectionChanged += ids => feedback.Text = DemoStrings.F(
            "对齐方式按钮组：{0}",
            "Alignment group: {0}",
            string.Join(", ", ids));

        var multiGroup = new MacToggleButtonGroup(allowMultipleSelection: true)
            .AddOption("bold", DemoStrings.T("加粗", "Bold"))
            .AddOption("italic", DemoStrings.T("斜体", "Italic"))
            .AddOption("underline", DemoStrings.T("下划线", "Underline"))
            .AddOption("mono", DemoStrings.T("等宽", "Mono"));
        multiGroup.Select("bold");
        multiGroup.Select("mono");
        multiGroup.SelectionChanged += ids => feedback.Text = DemoStrings.F(
            "排版格式标记：{0}",
            "Formatting flags: {0}",
            ids.Count == 0 ? DemoStrings.T("无", "None") : string.Join(", ", ids));

        groupsRow.AddRange(singleGroup, multiGroup);
        toggleBody.AddRange(toggleStrip, groupsRow);

        page.Add(new MacCard(
            DemoStrings.T("切换按钮与连体切换按钮组", "Toggle Buttons & Connected Toggle Groups"),
            DemoStrings.T("独立高亮 MacToggleButton 胶囊，以及单选/多选连体 MacToggleButtonGroup", "Standalone illuminated MacToggleButton pills and single/multi-select MacToggleButtonGroup strips"))
        {
            Content = toggleBody
        });

        // --- 5. Switches, Checkboxes, Radios & Segmented Controls (2-Column Grid) ---
        var switchStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        var sw1 = new MacSwitch(true, DemoStrings.T("自动切换深色外观", "Automatic Dark Appearance"), ControlSize.Regular);
        var sw2 = new MacSwitch(true, DemoStrings.T("原彩显示色温自适应", "True Tone Display Adaptation"), ControlSize.Regular);
        var sw3 = new MacSwitch(false, DemoStrings.T("减弱动态过渡效果", "Reduce Motion Transitions"), ControlSize.Regular);
        var sw4 = new MacSwitch(true, DemoStrings.T("紧凑工具栏开关", "Compact Toolbar Switch"), ControlSize.Small);
        sw1.SnapAnimation();
        sw2.SnapAnimation();
        sw3.SnapAnimation();
        sw4.SnapAnimation();
        switchStack.AddRange(sw1, sw2, sw3, sw4);

        var checkRadioStack = new MacStackPanel(MacOrientation.Vertical, 9f);
        var indeterminateCheck = new MacCheckBox(DemoStrings.T("混合选中状态（半选）", "Mixed Selection (Indeterminate)"), false)
        {
            IsIndeterminate = true
        };
        checkRadioStack.AddRange(
            new MacCheckBox(DemoStrings.T("启用 Apple Squircle 曲率圆角", "Enable Squircle Corner Smoothing"), true),
            new MacCheckBox(DemoStrings.T("显示窗口工具栏副标题", "Show Window Toolbar Subtitles"), false),
            indeterminateCheck,
            new MacRadioButton(DemoStrings.T("ProMotion 120 Hz 自适应帧率", "ProMotion 120 Hz Pacing"), "buttons-refresh", true),
            new MacRadioButton(DemoStrings.T("标准 60 Hz 刷新节拍", "Standard 60 Hz Pacing"), "buttons-refresh", false),
            new MacRadioButton(DemoStrings.T("低功耗 30 Hz 节能刷新", "Low Power 30 Hz Pacing"), "buttons-refresh", false));

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("弹簧切换开关", "Spring Toggle Switches"),
                DemoStrings.T("RK4 弹簧物理动画与触感滑块微拉伸", "RK4 spring physics with tactile thumb stretch"))
            { Content = switchStack },
            new MacCard(
                DemoStrings.T("复选框与单选按钮", "Checkboxes & Radio Buttons"),
                DemoStrings.T("选中、未选、半选态以及互斥单选分组", "Checked, unchecked, indeterminate & mutually exclusive groups"))
            { Content = checkRadioStack }));

        var segStack = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.Start
        };
        var seg1 = new MacSegmentedControl(
            DemoStrings.T("图标", "Icons"),
            DemoStrings.T("列表", "List"),
            DemoStrings.T("分栏", "Columns"),
            DemoStrings.T("画廊", "Gallery"))
        { SelectedIndex = 1 };
        seg1.SnapAnimation();
        var seg2 = new MacSegmentedControl(
            DemoStrings.T("日", "Day"),
            DemoStrings.T("周", "Week"),
            DemoStrings.T("月", "Month"),
            DemoStrings.T("年", "Year"))
        { Size = ControlSize.Small, SelectedIndex = 2 };
        seg2.SnapAnimation();
        segStack.AddRange(seg1, seg2);

        page.Add(new MacCard(
            DemoStrings.T("分段控制器 · MacSegmentedControl", "Segmented Controls"),
            DemoStrings.T("弹簧驱动的平滑滑动选中胶囊", "Spring-animated sliding selection pill"))
        { Content = segStack });

        return page;
    }
}
