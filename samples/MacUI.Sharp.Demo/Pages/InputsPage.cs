using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 3: Rich Text &amp; Form Inputs featuring validated text fields, Spotlight search,
/// Xcode line-numbered text area, numeric currency/percent steppers, 6-digit Apple ID OTP boxes,
/// cloud upload dragger, live search highlighting, and selectable text.
/// </summary>
public static class InputsPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("输入与表单", "Inputs & Forms"),
            DemoStrings.T(
                "包含单行输入框、实时格式校验、搜索框、多行编辑区、数字调节框、6 位验证码、拖拽上传以及搜索高亮和可复制文本。",
                "Text fields with live validation, search boxes, multi-line editor, numeric steppers, 6-digit verification codes, drag-and-drop upload, and text highlights.")));

        // --- 1. Single-Line Fields & Live MacValidationResult Error Halo ---
        var fieldsBody = new MacStackPanel(MacOrientation.Vertical, 10f);
        var formStatus = new MacLabel(
            DemoStrings.T(
                "试着修改下面的邮箱地址，格式不对时会实时提示。",
                "Try editing the email below to see instant validation feedback."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var searchSpotlight = new MacSearchField(
            DemoStrings.T("搜索控件或页面…", "Search controls or pages..."))
        {
            Size = ControlSize.Large,
            Text = "MacGlassPanel"
        };
        var searchRegular = new MacSearchField(
            DemoStrings.T("输入关键词筛选…", "Filter by keyword..."));

        var nameField = new MacTextField(DemoStrings.T("应用显示名称", "Display name"))
        {
            Text = DemoStrings.T("MacUI.Sharp 示例", "MacUI.Sharp Demo")
        };
        var passField = new MacTextField(DemoStrings.T("请输入密码", "Enter password"))
        {
            IsPassword = true,
            Text = "cupertino-tahoe-26"
        };

        var emailValidator = new MacValidator<string>()
            .AddRule(
                MacValidationRules.Required(),
                DemoStrings.T("请填写电子邮箱地址。", "Email address is required."))
            .AddRule(
                MacValidationRules.Email(),
                DemoStrings.T("请输入有效的邮箱格式（例如 name@example.com）。", "Please enter a valid email (e.g. name@example.com)."));

        var emailField = new MacTextField("developer@example.com")
        {
            Text = "demo@invalid"
        };

        void ValidateEmail(string text)
        {
            MacValidationResult result = emailValidator.Validate(text);
            emailField.Validation = result.IsValid ? null : result;
            formStatus.Text = result.IsValid
                ? DemoStrings.F("邮箱格式正确：{0}", "Valid email: {0}", text)
                : DemoStrings.F("格式有误：{0}", "Please check: {0}", result.Message ?? string.Empty);
        }

        ValidateEmail(emailField.Text);
        emailField.TextChanged += ValidateEmail;

        var emailFixRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f);
        var fixEmailBtn = new MacPushButton(
            DemoStrings.T("填入有效邮箱", "Fill Valid Email"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        fixEmailBtn.Clicked += () => emailField.Text = "hello@macui.dev";
        var breakEmailBtn = new MacPushButton(
            DemoStrings.T("演示错误提示", "Test Error State"),
            MacButtonVariant.Destructive,
            ControlSize.Small);
        breakEmailBtn.Clicked += () => emailField.Text = "invalid-email@";
        emailFixRow.AddRange(fixEmailBtn, breakEmailBtn);

        fieldsBody.AddRange(
            searchSpotlight,
            searchRegular,
            DemoChrome.CreateTwoColumnGrid(nameField, passField, 12f),
            new MacLabel(
                DemoStrings.T("实时邮箱格式校验", "Email Input with Live Validation"),
                MacTypographyRole.Caption1)
            { IsSecondary = true },
            emailField,
            emailFixRow,
            formStatus);

        page.Add(new MacCard(
            DemoStrings.T("文本、密码、搜索框与实时校验", "Text, Password, Search & Live Validation"),
            DemoStrings.T("柔和焦点光环、密码圆点隐藏与实时输入格式校验", "Soft focus ring, password masking & instant validation feedback"))
        {
            Content = fieldsBody
        });

        // --- 2. Numeric Up/Down (Currency & Percent) | 6-Digit Apple ID 2FA OTP Input ---
        var numStack = new MacStackPanel(MacOrientation.Vertical, 10f);

        var priceNumeric = new MacNumericUpDown(value: 2499.00, minimum: 0, maximum: 50000, step: 50, decimalPlaces: 2)
        {
            Prefix = DemoStrings.T("¥", "$")
        };
        var opacityNumeric = new MacNumericUpDown(value: 85, minimum: 0, maximum: 100, step: 5, decimalPlaces: 0)
        {
            Suffix = "%"
        };
        var fpsNumeric = new MacNumericUpDown(value: 120, minimum: 30, maximum: 240, step: 10, decimalPlaces: 0)
        {
            Suffix = " fps"
        };

        var numReadout = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void SyncNumericReadout() =>
            numReadout.Text = DemoStrings.F(
                "预算：{0} · 不透明度：{1} · 目标帧率：{2}",
                "Budget: {0} · Opacity: {1} · Target: {2}",
                priceNumeric.DisplayText,
                opacityNumeric.DisplayText,
                fpsNumeric.DisplayText);

        SyncNumericReadout();
        priceNumeric.ValueChanged += _ => SyncNumericReadout();
        opacityNumeric.ValueChanged += _ => SyncNumericReadout();
        fpsNumeric.ValueChanged += _ => SyncNumericReadout();

        numStack.AddRange(
            new MacLabel(DemoStrings.T("设备预算（货币前缀）", "Budget (Currency Prefix)"), MacTypographyRole.Caption1) { IsSecondary = true },
            priceNumeric,
            new MacLabel(DemoStrings.T("玻璃不透明度（百分比）", "Glass Opacity (Percent)"), MacTypographyRole.Caption1) { IsSecondary = true },
            opacityNumeric,
            new MacLabel(DemoStrings.T("目标帧率", "Target Frame Rate"), MacTypographyRole.Caption1) { IsSecondary = true },
            fpsNumeric,
            numReadout);

        var otpStack = new MacStackPanel(MacOrientation.Vertical, 11f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.Start
        };

        var otpStatus = new MacLabel(
            DemoStrings.T("请输入发送到你设备的 6 位验证码。", "Enter the 6-digit verification code sent to your device."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var otpInput = new MacOtpInput(length: 6)
        {
            Code = "482910"
        };
        otpInput.Completed += code =>
        {
            otpStatus.Text = DemoStrings.F("验证码已通过：{0}", "Code verified: {0}", code);
            ctx.ToastManager.Success(DemoStrings.F("6 位验证码 {0} 验证成功！", "Verification code {0} accepted!", code));
        };
        otpInput.CodeChanged += code =>
        {
            if (code.Length < 6)
                otpStatus.Text = DemoStrings.F("已输入 {0}/6 位数字…", "Entered {0}/6 digits…", code.Length);
        };

        var pinInput = new MacOtpInput(length: 4)
        {
            IsMasked = true,
            Code = "2026"
        };

        var otpBtnRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f);
        var clearOtpBtn = new MacPushButton(DemoStrings.T("清空验证码", "Clear Code"), MacButtonVariant.Secondary, ControlSize.Small);
        clearOtpBtn.Clicked += () => otpInput.Clear();
        var fillOtpBtn = new MacPushButton(DemoStrings.T("自动填充 638204", "AutoFill 638204"), MacButtonVariant.Primary, ControlSize.Small);
        fillOtpBtn.Clicked += () => otpInput.Code = "638204";
        otpBtnRow.AddRange(clearOtpBtn, fillOtpBtn);

        otpStack.AddRange(
            new MacLabel(DemoStrings.T("6 位数字验证码", "6-Digit Verification Code"), MacTypographyRole.Headline),
            otpInput,
            otpStatus,
            new MacLabel(DemoStrings.T("4 位隐私密码（密文遮罩）", "4-Digit Masked PIN"), MacTypographyRole.Caption1) { IsSecondary = true },
            pinInput,
            otpBtnRow);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("数字步进框（MacNumericUpDown）", "Numeric Stepper (MacNumericUpDown)"),
                DemoStrings.T("支持货币与百分比单位、小数精度与上下微调按钮", "Supports prefixes, suffixes, decimals & stepper buttons"))
            { Content = numStack },
            new MacCard(
                DemoStrings.T("验证码输入框（MacOtpInput）", "Verification Code (MacOtpInput)"),
                DemoStrings.T("自动跳格输入，支持整段粘贴与密文遮罩", "Auto-advancing digit boxes with paste & mask support"))
            { Content = otpStack }));

        // --- 3. Multi-Line Xcode Code Editor (MacTextArea) ---
        var codeStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        var codeArea = new MacTextArea(
            DemoStrings.T("在这里输入多行文本或代码片段…", "Write multi-line notes or code here..."))
        {
            ShowLineNumbers = true,
            WordWrap = false,
            FontSize = 12.5f,
            Height = 180f,
            Text =
                "using MacUI.Sharp.Controls;\n" +
                "using MacUI.Sharp.Theme;\n\n" +
                "var root = new MacWindowRoot(MacTheme.Dark(MacVisualStyle.LiquidGlass));\n" +
                "root.TitleBar.Title = \"Apple Silicon Studio\";\n" +
                "root.Content = new MacGlassPanel(\"Control Center\", \"28px Skia Backdrop Blur\")\n" +
                "{\n" +
                "    Content = new MacSwitch(true, \"Enable ProMotion 120Hz Springs\")\n" +
                "};"
        };

        var codeMetrics = new MacLabel(
            DemoStrings.F("行数：{0} · 字符数：{1}", "Lines: {0} · Characters: {1}", codeArea.LineCount, codeArea.Text.Length),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };
        codeArea.TextChanged += t => codeMetrics.Text = DemoStrings.F(
            "行数：{0} · 字符数：{1}",
            "Lines: {0} · Characters: {1}",
            codeArea.LineCount,
            t.Length);

        var codeToolbar = new MacWrapPanel(MacOrientation.Horizontal, 10f, 6f);
        var lineNumToggle = new MacCheckBox(DemoStrings.T("显示行号", "Line Numbers"), true)
        {
            MinWidth = DemoStrings.IsChinese ? 92f : 114f
        };
        lineNumToggle.CheckedChanged += show => codeArea.ShowLineNumbers = show;
        var wrapToggle = new MacCheckBox(DemoStrings.T("自动换行", "Word Wrap"), false)
        {
            MinWidth = DemoStrings.IsChinese ? 92f : 104f
        };
        wrapToggle.CheckedChanged += wrap => codeArea.WordWrap = wrap;
        var undoBtn = new MacPushButton(DemoStrings.T("撤销", "Undo"), MacButtonVariant.Secondary, ControlSize.Small);
        undoBtn.Clicked += () => codeArea.Undo();
        var redoBtn = new MacPushButton(DemoStrings.T("重做", "Redo"), MacButtonVariant.Secondary, ControlSize.Small);
        redoBtn.Clicked += () => codeArea.Redo();

        codeToolbar.AddRange(lineNumToggle, wrapToggle, undoBtn, redoBtn, codeMetrics);
        codeStack.AddRange(codeArea, codeToolbar);

        page.Add(new MacCard(
            DemoStrings.T("多行文本与代码编辑（MacTextArea）", "Multi-Line Editor (MacTextArea)"),
            DemoStrings.T("支持行号显示、自动换行、撤销重做与文本选中", "Line numbers, word wrap, undo/redo & text selection"))
        {
            Content = codeStack
        });

        // --- 4. Cloud File Upload Dragger | Live Search Highlight & Selectable Text ---
        var uploadStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        var dragger = new MacFileUploadDragger(
            title: DemoStrings.T("将图片、文档或代码文件拖到这里上传", "Drop images, documents, or code files here"),
            subtitle: DemoStrings.T("支持 PNG、SVG、JSON、PDF 等格式，单个文件最大 250 MB", "Supports PNG, SVG, JSON, PDF and more, up to 250 MB"))
        {
            AcceptedExtensions = new[] { ".cs", ".sksl", ".png", ".pdf", ".json" }
        };
        dragger.AddFiles(new[]
        {
            "MacUI.Sharp.csproj",
            "LiquidGlassBackdrop.sksl",
            "TahoeWallpaper-6K.png"
        });

        int assetNum = 1;
        dragger.BrowseClicked += () =>
        {
            string file = $"StudioSnapshot_{assetNum++:00}.png";
            dragger.AddFiles(new[] { file });
            ctx.ToastManager.Show(
                DemoStrings.F("已将 {0} 加入上传队列。", "Queued {0} for upload.", file),
                MacAlertSeverity.Success,
                2.2);
        };
        uploadStack.Add(dragger);

        var textUtilStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        string defaultHighlightQuery = DemoStrings.T("液态玻璃", "Liquid Glass");
        var highlightQueryField = new MacSearchField(
            DemoStrings.T("输入需要实时高亮的词组…", "Type phrase to highlight..."))
        {
            Size = ControlSize.Small,
            Text = defaultHighlightQuery
        };

        var highlightText = new MacSearchHighlightText(
            text: DemoStrings.T(
                "macOS 26 带来了全新的 液态玻璃 视觉风格，让卡片和弹窗自然融入背景色彩。每一张 液态玻璃 卡片都有清透的亮边，并在浅色与深色模式下保持清晰易读。",
                "macOS 26 introduces Liquid Glass — a soft translucent style that blends cards naturally with background color. Every Liquid Glass surface stays crisp and readable in both Light and Dark modes."),
            highlightQuery: defaultHighlightQuery,
            role: MacTypographyRole.Body)
        {
            WordWrap = true
        };

        var matchCountLabel = new MacLabel(
            DemoStrings.F("找到 {0} 处高亮匹配", "Matches found: {0}", highlightText.MatchCount),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        highlightQueryField.TextChanged += q =>
        {
            highlightText.HighlightQuery = q;
            matchCountLabel.Text = DemoStrings.F("找到 {0} 处高亮匹配", "Matches found: {0}", highlightText.MatchCount);
        };

        var selectable = new MacSelectableText(
            DemoStrings.T(
                "MacUI.Sharp 可直接运行在 Windows 与 Linux 桌面上，无需安装额外界面框架。用鼠标拖选这段文字，或按 Ctrl+A / Ctrl+C 试试复制效果。",
                "MacUI.Sharp runs directly on Windows and Linux desktops with no extra UI framework required. Drag across this paragraph or press Ctrl+A / Ctrl+C to copy it."),
            MacTypographyRole.Subheadline)
        {
            WordWrap = true
        };

        var copySelectableBtn = new MacPushButton(
            DemoStrings.T("全选并复制文本", "Select All & Copy"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        copySelectableBtn.Clicked += () =>
        {
            selectable.SelectAll();
            selectable.Copy();
            ctx.ToastManager.Success(DemoStrings.T("已将选中文字复制到剪贴板。", "Copied text to clipboard."));
        };

        textUtilStack.AddRange(
            new MacLabel(DemoStrings.T("搜索词实时高亮（MacSearchHighlightText）", "Live Search Highlight"), MacTypographyRole.Headline),
            highlightQueryField,
            highlightText,
            matchCountLabel,
            new MacDivider(),
            new MacLabel(DemoStrings.T("可选中复制的只读文本（MacSelectableText）", "Selectable Read-Only Text"), MacTypographyRole.Headline),
            selectable,
            copySelectableBtn);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("拖拽上传区（MacFileUploadDragger）", "File Dropzone (MacFileUploadDragger)"),
                DemoStrings.T("虚线文件拖放区，支持点击选择与文件标签移除", "Dashed dropzone with file picker & removable file chips"))
            { Content = uploadStack },
            new MacCard(
                DemoStrings.T("搜索高亮与可复制文本", "Search Highlight & Selectable Text"),
                DemoStrings.T("实时高亮匹配词组，以及支持快捷键复制的只读文本", "Live keyword highlighting & keyboard-copyable read-only text"))
            { Content = textUtilStack }));

        return page;
    }
}
