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
            DemoStrings.T("文本与表单输入", "Rich Text & Form Inputs"),
            DemoStrings.T(
                "内凹 macOS 文本输入框与实时校验光环、聚光灯搜索胶囊、Xcode 行号代码编辑器、货币/百分比数值步进器、Apple ID 六位验证码及云端拖拽上传区。",
                "Recessed macOS text fields with live validation halos, Spotlight search pills, multi-line Xcode code editors, currency/percent numeric steppers, Apple ID 2FA OTP inputs, and cloud dropzones.")));

        // --- 1. Single-Line Fields & Live MacValidationResult Error Halo ---
        var fieldsBody = new MacStackPanel(MacOrientation.Vertical, 10f);
        var formStatus = new MacLabel(
            DemoStrings.T(
                "编辑下方邮箱输入框，即可观察 MacValidator<string> 实时驱动红色校验光环。",
                "Edit the email field below to watch live MacValidator<string> validation update the red halo."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var searchSpotlight = new MacSearchField(
            DemoStrings.T("在工作台中执行 Spotlight 聚光灯快速搜索…", "Spotlight quick search across workspace..."))
        {
            Size = ControlSize.Large,
            Text = "MacGlassPanel"
        };
        var searchRegular = new MacSearchField(
            DemoStrings.T("按符号名称或 API 关键字筛选…", "Filter symbols or API tokens..."));

        var nameField = new MacTextField(DemoStrings.T("工作台显示名称", "Workspace display name"))
        {
            Text = DemoStrings.T("MacUI.Sharp 拟真工作台", "MacUI.Sharp Studio")
        };
        var passField = new MacTextField(DemoStrings.T("钥匙串签名密码", "Keychain signing passphrase"))
        {
            IsPassword = true,
            Text = "cupertino-tahoe-26"
        };

        var emailValidator = new MacValidator<string>()
            .AddRule(
                MacValidationRules.Required(),
                DemoStrings.T("必须填写 Apple ID 电子邮箱地址。", "Apple ID email address is required."))
            .AddRule(
                MacValidationRules.Email(),
                DemoStrings.T("请输入有效的 Apple ID 邮箱（例如 designer@apple.com）。", "Enter a valid Apple ID email (e.g. designer@apple.com)."));

        var emailField = new MacTextField("developer@apple.com")
        {
            Text = "studio@invalid"
        };

        void ValidateEmail(string text)
        {
            MacValidationResult result = emailValidator.Validate(text);
            emailField.Validation = result.IsValid ? null : result;
            formStatus.Text = result.IsValid
                ? DemoStrings.F("已通过 Apple ID 校验：{0}", "Valid Apple ID verified: {0}", text)
                : DemoStrings.F("校验未通过：{0}", "Validation failed: {0}", result.Message ?? string.Empty);
        }

        ValidateEmail(emailField.Text);
        emailField.TextChanged += ValidateEmail;

        var emailFixRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f);
        var fixEmailBtn = new MacPushButton(
            DemoStrings.T("填入有效邮箱", "Fill Valid Email"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        fixEmailBtn.Clicked += () => emailField.Text = "studio@macui.dev";
        var breakEmailBtn = new MacPushButton(
            DemoStrings.T("触发错误光环", "Trigger Error Halo"),
            MacButtonVariant.Destructive,
            ControlSize.Small);
        breakEmailBtn.Clicked += () => emailField.Text = "invalid-email@";
        emailFixRow.AddRange(fixEmailBtn, breakEmailBtn);

        fieldsBody.AddRange(
            searchSpotlight,
            searchRegular,
            DemoChrome.CreateTwoColumnGrid(nameField, passField, 12f),
            new MacLabel(
                DemoStrings.T("实时校验 Apple ID 输入框（MacValidationResult）", "Validated Apple ID Field (Live MacValidationResult)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true },
            emailField,
            emailFixRow,
            formStatus);

        page.Add(new MacCard(
            DemoStrings.T("文本、密码、搜索框与实时表单校验", "Text, Password, Search & Live Validation"),
            DemoStrings.T("3px 半透明 macOS 焦点光环、密码圆点遮罩与红色校验错误提示", "3px translucent macOS focus ring, password bullets & red validation error halo"))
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
            new MacLabel(DemoStrings.T("Studio Display 预算（货币前缀）", "Studio Display Price (Currency Prefix)"), MacTypographyRole.Caption1) { IsSecondary = true },
            priceNumeric,
            new MacLabel(DemoStrings.T("液态玻璃着色不透明度（百分比后缀）", "Liquid Glass Tint Opacity (Percent Suffix)"), MacTypographyRole.Caption1) { IsSecondary = true },
            opacityNumeric,
            new MacLabel(DemoStrings.T("ProMotion 目标刷新率", "ProMotion Refresh Target"), MacTypographyRole.Caption1) { IsSecondary = true },
            fpsNumeric,
            numReadout);

        var otpStack = new MacStackPanel(MacOrientation.Vertical, 11f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.Start
        };

        var otpStatus = new MacLabel(
            DemoStrings.T("请输入已发送至您 Mac 的 6 位 Apple ID 双重认证码。", "Enter the 6-digit Apple ID verification code sent to your Mac."),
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
            otpStatus.Text = DemoStrings.F("Apple ID 双重认证已通过：{0}", "Apple ID 2FA verified cleanly: {0}", code);
            ctx.ToastManager.Success(DemoStrings.F("六位安全验证码 {0} 校验成功！", "Two-factor code {0} verified!", code));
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
            new MacLabel(DemoStrings.T("Apple ID 6 位安全验证码", "Apple ID 6-Digit Verification"), MacTypographyRole.Headline),
            otpInput,
            otpStatus,
            new MacLabel(DemoStrings.T("钥匙串加密 PIN（4 位遮罩）", "Masked Keychain PIN (4-Digit)"), MacTypographyRole.Caption1) { IsSecondary = true },
            pinInput,
            otpBtnRow);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacNumericUpDown · 数值步进框", "MacNumericUpDown"),
                DemoStrings.T("支持前后缀格式、小数精度与内置 NSStepper 步进按钮", "Formatted prefixes, suffixes, decimals & embedded NSStepper"))
            { Content = numStack },
            new MacCard(
                DemoStrings.T("MacOtpInput · Apple ID 验证码", "MacOtpInput · Apple ID 2FA"),
                DemoStrings.T("自动跳格 Squircle 数字格，支持粘贴与密文遮罩", "Auto-advancing Squircle digit boxes with paste & mask support"))
            { Content = otpStack }));

        // --- 3. Multi-Line Xcode Code Editor (MacTextArea) ---
        var codeStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        var codeArea = new MacTextArea(
            DemoStrings.T("在此编写 C# 或 Swift 风格的 MacUI.Sharp 声明式界面代码…", "Write C# or Swift-inspired MacUI.Sharp layout code..."))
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
            DemoStrings.T("MacTextArea · Xcode 多行代码编辑器", "MacTextArea · Xcode Multi-Line Editor"),
            DemoStrings.T("左侧行号栏、撤销/重做历史栈、选区高亮与原生覆盖滚动条", "Line-number gutter, undo/redo history, text selection & native overlay scrolling"))
        {
            Content = codeStack
        });

        // --- 4. Cloud File Upload Dragger | Live Search Highlight & Selectable Text ---
        var uploadStack = new MacStackPanel(MacOrientation.Vertical, 10f);
        var dragger = new MacFileUploadDragger(
            title: DemoStrings.T("将资源、着色器或 .csproj 文件拖拽到此处", "Drop Assets, Shaders, or .csproj Files Here"),
            subtitle: DemoStrings.T("支持 PNG、SVG、SKSL、JSON 与 C# 源码包，单文件上限 250 MB", "Supports PNG, SVG, SKSL, JSON, and C# source bundles up to 250 MB"))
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
                "macOS 26 Tahoe 引入了 液态玻璃 光学材质，可通过 Skia 背景高斯模糊实时折射环境色彩。每一张 液态玻璃 卡片都拥有锐利高光边框，并能在浅色与深色外观间自然自适应。",
                "macOS 26 Tahoe introduces Liquid Glass: a translucent optical material that refracts ambient color with Skia backdrop blur. Every Liquid Glass card renders crisp specular borders and adapts seamlessly between Light and Dark mode."),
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
                "MacUI.Sharp 内置零第三方依赖的 Win32（ANGLE Direct3D 11 -> WGL -> Software）与 Linux X11（EGL -> GLX -> Software）宿主。拖拽选中本段文字，或按下 Ctrl+A / Ctrl+C 即可复制。",
                "MacUI.Sharp ships zero-dependency P/Invoke hosts for Win32 (ANGLE D3D11 -> WGL -> Software) and Linux X11 (EGL -> GLX -> Software). Click and drag across this sentence or press Ctrl+A / Ctrl+C to copy."),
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
            ctx.ToastManager.Success(DemoStrings.T("已将可选文本复制到系统剪贴板。", "Copied selectable text to clipboard."));
        };

        textUtilStack.AddRange(
            new MacLabel(DemoStrings.T("MacSearchHighlightText（实时聚光灯高亮）", "MacSearchHighlightText (Live Spotlight Highlight)"), MacTypographyRole.Headline),
            highlightQueryField,
            highlightText,
            matchCountLabel,
            new MacDivider(),
            new MacLabel(DemoStrings.T("MacSelectableText（只读可复制文案）", "MacSelectableText (Copyable Read-Only Copy)"), MacTypographyRole.Headline),
            selectable,
            copySelectableBtn);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacFileUploadDragger · 云端上传区", "MacFileUploadDragger"),
                DemoStrings.T("虚线 iCloud 风格拖放区与可移除文件胶囊", "Dashed Apple iCloud dropzone with removable file pills"))
            { Content = uploadStack },
            new MacCard(
                DemoStrings.T("实时搜索高亮与可选复制排版", "Highlight & Selectable Typography"),
                DemoStrings.T("即时匹配高亮文本块与支持键盘复制的只读正文", "Real-time search match highlighting & keyboard-copyable text"))
            { Content = textUtilStack }));

        return page;
    }
}
