using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 5: Dropdowns, Tags &amp; Transfer featuring <see cref="MacPopUpButton"/>,
/// <see cref="MacComboBox"/>, <see cref="MacEditableComboBox"/>, <see cref="MacAutoCompleteBox"/>,
/// <see cref="MacMultiSelect"/>, <see cref="MacTagInput"/>, <see cref="MacCheckBoxList"/>,
/// and dual-pane <see cref="MacTransfer"/>.
/// </summary>
public static class SelectorsPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("选择器、标签与穿梭框", "Dropdowns, Tags & Transfer"),
            DemoStrings.T(
                "经典苹果蓝双箭头弹出式按钮（NSPopUpButton）、可搜索组合框、自动补全输入框、多选标签胶囊、自由关键词输入、复选框列表与双栏访达风格穿梭框。",
                "Iconic Apple blue double-chevron NSPopUpButtons, searchable combo boxes, autocomplete, multi-tag selectors, keyword inputs, check lists, and dual-pane Finder transfers.")));

        var status = new MacLabel(
            DemoStrings.T(
                "请选择下拉选项、输入关键词联想筛选、添加自定义标签或在左右栏之间穿梭模块。",
                "Select options, type to filter, add tags, or transfer modules between panes."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        // --- 1. Left Card: PopUpButton, ComboBox, EditableComboBox ---
        var dropdownCol = new MacStackPanel(MacOrientation.Vertical, 10f);

        string appleReleasesGroup = DemoStrings.T("APPLE 系统版本", "APPLE RELEASES");
        string hostTargetsGroup = DemoStrings.T("宿主运行平台", "HOST TARGETS");

        var popupBtn = new MacPopUpButton(DemoStrings.T("选择 macOS SDK...", "Choose macOS SDK..."))
        {
            IndicatorStyle = MacPopUpIndicatorStyle.DoubleChevronCapsule
        };
        popupBtn
            .AddItem(new MacSelectOption("tahoe26", DemoStrings.T("macOS 26 Tahoe（液态玻璃）", "macOS 26 Tahoe (Liquid Glass)"), appleReleasesGroup, MacIconGlyph.Sparkles))
            .AddItem(new MacSelectOption("sequoia15", DemoStrings.T("macOS 15 Sequoia（经典风格）", "macOS 15 Sequoia"), appleReleasesGroup, MacIconGlyph.Layers))
            .AddItem(new MacSelectOption("sonoma14", "macOS 14 Sonoma", appleReleasesGroup, MacIconGlyph.Settings))
            .AddItem(new MacSelectOption("win32", DemoStrings.T("Windows 11 · ANGLE Direct3D 11", "Windows 11 · ANGLE Direct3D 11"), hostTargetsGroup, MacIconGlyph.Shield))
            .AddItem(new MacSelectOption("linux", DemoStrings.T("Linux X11 · EGL / GLX 硬件加速", "Linux X11 · EGL / GLX"), hostTargetsGroup, MacIconGlyph.Folder));
        popupBtn.SelectedIndex = 0;
        popupBtn.SelectionChanged += opt =>
        {
            if (opt != null)
                status.Text = DemoStrings.F("MacPopUpButton 已选择：{0}", "MacPopUpButton selected: {0}", opt.Label);
        };

        var comboBox = new MacComboBox(
            DemoStrings.T("选择图形渲染后端...", "Select Rendering Backend..."),
            ControlSize.Regular,
            MacPopUpIndicatorStyle.SingleChevronCapsule);
        comboBox
            .AddItem(new MacSelectOption("auto", DemoStrings.T("自动检测 GPU + 软渲染降级", "Automatic GPU + Fallback"), Icon: MacIconGlyph.Sparkles))
            .AddItem(new MacSelectOption("angle", DemoStrings.T("ANGLE Direct3D 11（Win32 推荐）", "ANGLE Direct3D 11 (Win32)"), Icon: MacIconGlyph.Layers))
            .AddItem(new MacSelectOption("wgl", DemoStrings.T("OpenGL WGL 硬件加速", "OpenGL WGL Hardware"), Icon: MacIconGlyph.Settings))
            .AddItem(new MacSelectOption("egl", DemoStrings.T("X11 EGL 硬件加速", "X11 EGL Hardware"), Icon: MacIconGlyph.Settings))
            .AddItem(new MacSelectOption("cpu", DemoStrings.T("Skia 软件 CPU 渲染", "Skia Software CPU"), Icon: MacIconGlyph.Shield));
        comboBox.SelectedIndex = 0;
        comboBox.SelectionChanged += opt =>
        {
            if (opt != null)
                status.Text = DemoStrings.F("MacComboBox 已选择：{0}", "MacComboBox selected: {0}", opt.Label);
        };

        var editableCombo = new MacEditableComboBox(DemoStrings.T("输入或选择界面字体家族...", "Type or choose font family..."))
        {
            FilterOnType = true
        };
        editableCombo
            .AddItem(new MacSelectOption("sfpro", DemoStrings.T("SF Pro Display（苹果无衬线）", "SF Pro Display")))
            .AddItem(new MacSelectOption("pingfang", DemoStrings.T("苹方-简 / 微软雅黑（中文推荐）", "PingFang SC / Noto Sans SC")))
            .AddItem(new MacSelectOption("sfmono", DemoStrings.T("SF Mono（等宽代码字体）", "SF Mono")))
            .AddItem(new MacSelectOption("newyork", DemoStrings.T("New York Serif（苹果衬线）", "New York Serif")))
            .AddItem(new MacSelectOption("segoe", "Segoe UI Variable"))
            .AddItem(new MacSelectOption("inter", "Inter UI"))
            .AddItem(new MacSelectOption("jetbrains", "JetBrains Mono"));
        editableCombo.SelectedIndex = 0;
        editableCombo.SelectionChanged += opt =>
        {
            if (opt != null)
                status.Text = DemoStrings.F("MacEditableComboBox 已选用：{0}", "MacEditableComboBox chose: {0}", opt.Label);
        };

        dropdownCol.AddRange(
            new MacLabel(
                DemoStrings.T("MacPopUpButton（苹果蓝双箭头胶囊）", "MacPopUpButton (Apple Blue Double-Chevron Capsule)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            popupBtn,
            new MacLabel(
                DemoStrings.T("MacComboBox（单箭头胶囊下拉框）", "MacComboBox (Single-Chevron Capsule)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            comboBox,
            new MacLabel(
                DemoStrings.T("MacEditableComboBox（输入即筛选）", "MacEditableComboBox (Filter-on-Type)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            editableCombo);

        // --- 2. Right Card: AutoCompleteBox, MultiSelect, TagInput ---
        var tagCol = new MacStackPanel(MacOrientation.Vertical, 10f);

        var autoComplete = new MacAutoCompleteBox(DemoStrings.T("输入 MacUI.Sharp 控件类名...", "Type a MacUI.Sharp control name..."))
        {
            MinimumPrefixLength = 1,
            Text = "MacGlassPanel"
        };
        autoComplete.AddItems(new[]
        {
            "MacGlassPanel", "MacDataGrid", "MacDockWorkspace", "MacFileDialogView",
            "MacChatView", "MacColorPicker", "MacColorView", "MacTabView",
            "MacTimePicker", "MacDateRangePicker", "MacCommandPalette", "MacNotificationCenter",
            "MacToastManager", "MacTourOverlay", "MacChart", "MacMarkdownView",
            "MacTreeDataGrid", "MacTransfer"
        });
        autoComplete.ItemSelected += item =>
        {
            status.Text = DemoStrings.F("MacAutoCompleteBox 已选中：{0}", "MacAutoCompleteBox picked: {0}", item);
            ctx.ToastManager.Show(
                DemoStrings.F("已选中控件符号：{0}", "Selected control symbol: {0}", item),
                MacAlertSeverity.Info,
                2.2);
        };

        var multiSelect = new MacMultiSelect(DemoStrings.T("选择目标 .NET 运行时框架...", "Choose .NET target frameworks..."))
        {
            TagColor = MacTagColor.Blue,
            ShowClearButton = true,
            MaxVisibleTags = 4
        };
        multiSelect
            .AddItem(new MacSelectOption("net48", ".NET 4.8"))
            .AddItem(new MacSelectOption("net8.0", ".NET 8.0"))
            .AddItem(new MacSelectOption("net9.0", ".NET 9.0"))
            .AddItem(new MacSelectOption("net10.0", ".NET 10.0"))
            .AddItem(new MacSelectOption("net11.0", ".NET 11.0"));
        multiSelect.SelectedValues = new[] { "net48", "net8.0", "net11.0" };
        multiSelect.SelectionChanged += vals =>
            status.Text = DemoStrings.F(
                "MacMultiSelect 已启用 {0} 个目标框架：{1}",
                "MacMultiSelect active targets ({0}): {1}",
                vals.Count,
                string.Join(", ", vals));

        var tagInput = new MacTagInput(DemoStrings.T("输入关键词后按回车添加...", "Type keyword & press Enter..."))
        {
            TagColor = MacTagColor.Purple,
            MaxTags = 8
        };
        tagInput.AddTag("macOS 26");
        tagInput.AddTag(DemoStrings.T("液态玻璃", "Liquid Glass"));
        tagInput.AddTag("SkiaSharp");
        tagInput.AddTag(DemoStrings.T("Retina 2x 高分屏", "Retina 2x"));
        tagInput.TagsChanged += tags =>
            status.Text = DemoStrings.F(
                "MacTagInput 当前标签（{0} 个）：{1}",
                "MacTagInput tags ({0}): {1}",
                tags.Count,
                string.Join(", ", tags));

        tagCol.AddRange(
            new MacLabel(
                DemoStrings.T("MacAutoCompleteBox（实时控件符号联想）", "MacAutoCompleteBox (Live Symbol Suggestions)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            autoComplete,
            new MacLabel(
                DemoStrings.T("MacMultiSelect（可移除标签胶囊 + 下拉多选）", "MacMultiSelect (Removable Tag Pills + Dropdown)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            multiSelect,
            new MacLabel(
                DemoStrings.T("MacTagInput（自由输入关键词标签）", "MacTagInput (Free-Form Keyword Chips)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            tagInput);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("弹出式按钮与组合选择器", "PopUp & Combo Selectors"),
                DemoStrings.T("原生 NSPopUpButton、MacComboBox 与可筛选 MacEditableComboBox", "Native NSPopUpButton, MacComboBox & filterable MacEditableComboBox"))
            { Content = dropdownCol },
            new MacCard(
                DemoStrings.T("自动补全、多选器与标签输入", "Autocomplete, Multi-Select & Tag Input"),
                DemoStrings.T("实时输入联想、多选标签胶囊与自由关键词输入", "Typeahead suggestions, multi-tag capsules & freeform tags"))
            { Content = tagCol }));

        // --- 3. CheckBoxList & Dual-Pane Transfer ---
        var checkList = new MacCheckBoxList
        {
            ShowSelectAll = true,
            SelectAllLabel = DemoStrings.T("全部渲染引擎特性", "All Rendering Capabilities"),
            ShowAlternatingRows = true,
            RowHeight = 38f
        };
        checkList
            .AddItem(new MacCheckBoxListItem(
                "squircle",
                DemoStrings.T("G2 连续超椭圆圆角", "G2 Continuous Squircles"),
                DemoStrings.T("苹果原生贝塞尔连续曲率圆角", "Apple Bezier superellipse corners"),
                MacIconGlyph.Sparkles))
            .AddItem(new MacCheckBoxListItem(
                "blur",
                DemoStrings.T("真实背景高斯模糊", "Real Backdrop Blur"),
                DemoStrings.T("28px–42px Skia SaveLayer 实时滤镜", "28px–42px Skia SaveLayer filters"),
                MacIconGlyph.Layers))
            .AddItem(new MacCheckBoxListItem(
                "oklch",
                DemoStrings.T("OKLCH 感知色彩空间", "OKLCH Perceptual Color"),
                DemoStrings.T("浅色/深色主题动态色相保真", "Dynamic light/dark hue preservation"),
                MacIconGlyph.Palette))
            .AddItem(new MacCheckBoxListItem(
                "springs",
                DemoStrings.T("RK4 弹簧物理引擎", "RK4 Spring Physics"),
                DemoStrings.T("120Hz 帧率无关顺滑阻尼动画", "120Hz frame-rate independent springs"),
                MacIconGlyph.Sliders))
            .AddItem(new MacCheckBoxListItem(
                "dpi",
                DemoStrings.T("多显示器 Retina DPI", "Per-Monitor Retina DPI"),
                DemoStrings.T("清晰锐利的 1x / 2x / 3x 矢量缩放", "Crisp 1x / 2x / 3x scaling"),
                MacIconGlyph.Check));
        checkList.CheckedValues = new[] { "squircle", "blur", "oklch", "springs" };
        checkList.CheckedChanged += checkedIds =>
            status.Text = DemoStrings.F(
                "MacCheckBoxList 已启用 {0} / {1} 项渲染特性。",
                "MacCheckBoxList enabled {0} of {1} features.",
                checkedIds.Count,
                checkList.Items.Count);

        var transfer = new MacTransfer(
            DemoStrings.T("可选扩展模块", "Available Packages"),
            DemoStrings.T("已包含在工作台", "Included in Studio"))
        {
            ShowSearch = true,
            SearchPlaceholder = DemoStrings.T("筛选模块...", "Filter packages..."),
            ShowAlternatingRows = true,
            Height = 304f
        };
        transfer.SetSourceItems(new[]
        {
            new MacSelectOption("vulkan", DemoStrings.T("Vulkan 后端探测支持", "Vulkan Probe Support")),
            new MacSelectOption("telemetry", DemoStrings.T("OpenTelemetry 遥测导出", "OpenTelemetry Exporter")),
            new MacSelectOption("a11y", DemoStrings.T("旁白无障碍桥接（VoiceOver）", "VoiceOver Automation Bridge")),
            new MacSelectOption("pdf", DemoStrings.T("矢量 PDF 快照导出器", "Vector PDF Snapshotter")),
            new MacSelectOption("l10n", DemoStrings.T("RTL 与多语言本地化包", "RTL & Localization Pack")),
            new MacSelectOption("themes", DemoStrings.T("Cupertino 复古主题包", "Cupertino Vintage Themes"))
        });
        transfer.SetTargetItems(new[]
        {
            new MacSelectOption("core", DemoStrings.T("MacUI.Sharp 核心引擎", "MacUI.Sharp Core")),
            new MacSelectOption("skia", DemoStrings.T("MacUI.Sharp.Skia 渲染器", "MacUI.Sharp.Skia")),
            new MacSelectOption("win32", DemoStrings.T("MacUI.Sharp.Win32 宿主", "MacUI.Sharp.Win32")),
            new MacSelectOption("linux", DemoStrings.T("MacUI.Sharp.Linux 宿主", "MacUI.Sharp.Linux"))
        });
        transfer.Transferred += (src, dst) =>
        {
            status.Text = DemoStrings.F(
                "MacTransfer 已更新：{0} 个可选 · {1} 个已包含在构建中。",
                "MacTransfer updated: {0} available · {1} included in build.",
                src.Count,
                dst.Count);
            ctx.ToastManager.Show(
                DemoStrings.F("构建包已更新：当前包含 {0} 个模块。", "Updated bundle: {0} modules included.", dst.Count),
                MacAlertSeverity.Success,
                2.2);
        };

        page.Add(DemoChrome.CreateWeightedTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacCheckBoxList · 复选框列表", "MacCheckBoxList"),
                DemoStrings.T("三态全选表头搭配访达风格交替斑马纹行", "Select-All tri-state header with alternating Finder rows"))
            { Content = checkList },
            new MacCard(
                DemoStrings.T("MacTransfer · 双栏穿梭框", "MacTransfer · Dual-Pane Picker"),
                DemoStrings.T("支持独立搜索筛选与圆形穿梭按钮的双栏选择器", "Searchable source/target panes with circular transfer controls"))
            { Content = transfer },
            0.85f,
            1.35f));

        page.Add(status);
        return page;
    }
}
