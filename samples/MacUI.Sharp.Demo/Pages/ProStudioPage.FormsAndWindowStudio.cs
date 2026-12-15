using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

public static partial class ProStudioPage
{
    // =========================================================================
    // V0.5 Showcase Card 3: MacForm + MacAsyncRelayCommand Live Validation
    // =========================================================================
    private static MacElement BuildV05FormAndAsyncCommandCard(DemoContext ctx)
    {
        var nameInput = new MacTextField(
            DemoStrings.T("请输入姓名（至少 2 个字符）", "Enter full name (min 2 chars)"))
        {
            Text = DemoStrings.T("林晓明", "Alex Chen")
        };

        var emailInput = new MacTextField(
            DemoStrings.T("请输入工作邮箱（如 alex@macui.dev）", "Enter work email (e.g. alex@macui.dev)"))
        {
            Text = "alex.chen@macui.dev"
        };

        Func<string?, bool> emailRegexRule = MacValidationRules.Pattern(@"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$");

        var nameValidator = new MacValidator<string>()
            .AddRule(value => MacValidationRules.Required(value), DemoStrings.T("开发者姓名不能为空。", "Developer name is required."))
            .AddRule(value => MacValidationRules.MinLength(value, 2), DemoStrings.T("姓名长度至少需要 2 个字符。", "Name must be at least 2 characters."));

        var emailValidator = new MacValidator<string>()
            .AddRule(value => MacValidationRules.Required(value), DemoStrings.T("工作邮箱不能为空。", "Work email is required."))
            .AddRule(value => MacValidationRules.Email(value), DemoStrings.T("请输入格式正确的邮箱地址。", "Please enter a valid email address."))
            .AddRule(value => emailRegexRule(value), DemoStrings.T("邮箱域名必须包含有效后缀（如 .dev / .com）。", "Email domain must contain a valid TLD (e.g. .dev / .com)."));

        var form = new MacForm(spacing: 10f)
        {
            ValidateOnChange = true
        };

        var nameField = new MacFormField(
            label: DemoStrings.T("开发者姓名", "Developer Name"),
            input: nameInput,
            isRequired: true,
            validator: () => nameValidator.Validate(nameInput.Text),
            hint: DemoStrings.T("必填项 · 实时响应输入变化", "Required · validates live as you type"));

        var emailField = new MacFormField(
            label: DemoStrings.T("工作邮箱", "Work Email"),
            input: emailInput,
            isRequired: true,
            validator: () => emailValidator.Validate(emailInput.Text),
            hint: DemoStrings.T("使用 MacValidationRules.Email 与正则规则联动校验", "Validated via MacValidationRules.Email & regex pattern"));

        form.AddField(nameField);
        form.AddField(emailField);

        var statusChip = new DemoChrome.StatusChip(
            DemoStrings.T("就绪 · 校验通过", "Ready · Valid"),
            highlight: true);

        var dirtyTag = new MacTag(DemoStrings.T("未修改", "Clean"), MacTagColor.Neutral);
        var runningTag = new MacTag("IsRunning: false", MacTagColor.Neutral);

        var resultLabel = new MacLabel(
            DemoStrings.T(
                "点击「异步提交」触发 900 ms 模拟请求，MacAsyncRelayCommand 会在执行期间自动禁用按钮以防止重复重入提交。",
                "Click Submit Async to run a 900 ms async task — MacAsyncRelayCommand automatically guards re-entrancy via IsRunning."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        int completedSubmits = 0;
        var lifecycleSync = new object();
        CancellationTokenSource? pageLifecycleCts = new CancellationTokenSource();
        int lifecycleGeneration = 0;
        bool isDetached = false;

        int CaptureLifecycleState(out bool detachedNow)
        {
            lock (lifecycleSync)
            {
                detachedNow = isDetached;
                return lifecycleGeneration;
            }
        }

        bool IsLifecycleActive(int expectedGeneration)
        {
            lock (lifecycleSync)
                return !isDetached && lifecycleGeneration == expectedGeneration;
        }

        bool TryCreateLinkedSubmissionCts(
            CancellationToken commandToken,
            out CancellationTokenSource? linkedCts,
            out int submitGeneration)
        {
            lock (lifecycleSync)
            {
                if (isDetached || pageLifecycleCts == null || pageLifecycleCts.IsCancellationRequested)
                {
                    linkedCts = null;
                    submitGeneration = lifecycleGeneration;
                    return false;
                }

                linkedCts = CancellationTokenSource.CreateLinkedTokenSource(commandToken, pageLifecycleCts.Token);
                submitGeneration = lifecycleGeneration;
                return true;
            }
        }

        var submitCommand = new MacAsyncRelayCommand(
            execute: async ct =>
            {
                if (!TryCreateLinkedSubmissionCts(ct, out CancellationTokenSource? linkedCts, out int submitGeneration) ||
                    linkedCts == null)
                {
                    return;
                }

                using (linkedCts)
                {
                    CancellationToken token = linkedCts.Token;
                    bool ok = await form.TrySubmitAsync(token);
                    if (token.IsCancellationRequested || !IsLifecycleActive(submitGeneration))
                        return;

                    if (!ok)
                    {
                        MacDispatcher.Post(() =>
                        {
                            if (!IsLifecycleActive(submitGeneration))
                                return;

                            statusChip.Text = DemoStrings.F("校验失败 ({0})", "Invalid ({0})", form.Errors.Count);
                            resultLabel.Text = DemoStrings.T(
                                "表单校验未通过：已自动定位并聚焦首个错误字段。",
                                "Validation failed: automatically focused the first invalid field.");
                            ctx.ToastManager.Warning(DemoStrings.T("请先修正标红的表单校验错误。", "Please resolve the highlighted validation errors first."));
                        });
                        return;
                    }

                    MacDispatcher.Post(() =>
                    {
                        if (!IsLifecycleActive(submitGeneration))
                            return;

                        resultLabel.Text = DemoStrings.T(
                            "异步提交执行中（900 ms）… IsRunning = true 已自动锁定按钮防止重入，可随时点击「取消」。",
                            "Submitting asynchronously (900 ms)... IsRunning = true locks re-entrancy; click Cancel anytime.");
                    });

                    await Task.Delay(900, token);
                    if (token.IsCancellationRequested || !IsLifecycleActive(submitGeneration))
                        return;

                    int count = Interlocked.Increment(ref completedSubmits);

                    MacDispatcher.Post(() =>
                    {
                        if (!IsLifecycleActive(submitGeneration) || token.IsCancellationRequested)
                            return;

                        string finalName = nameInput.Text.Trim();
                        string finalEmail = emailInput.Text.Trim();
                        form.ResetDirty();
                        statusChip.Text = DemoStrings.F("已提交 #{0}", "Submitted #{0}", count);
                        resultLabel.Text = DemoStrings.F(
                            "第 {0} 次异步提交成功：{1} <{2}>（零重入 · 表单脏状态已重置）",
                            "Async submission #{0} succeeded: {1} <{2}> (re-entrancy guarded · dirty state reset)",
                            count,
                            finalName,
                            finalEmail);
                        ctx.ToastManager.Success(DemoStrings.F(
                            "表单已通过 MacAsyncRelayCommand 提交：{0}",
                            "Form submitted via MacAsyncRelayCommand: {0}",
                            finalName));
                    });
                }
            },
            canExecute: () =>
            {
                CaptureLifecycleState(out bool detachedNow);
                return !detachedNow && form.IsValid;
            },
            onException: ex =>
            {
                int eventGeneration = CaptureLifecycleState(out bool detachedNow);
                if (detachedNow)
                    return;

                MacDispatcher.Post(() =>
                {
                    if (!IsLifecycleActive(eventGeneration))
                        return;

                    resultLabel.Text = ex.Message;
                    ctx.ToastManager.Error(ex.Message);
                });
            });

        var submitButton = new MacPushButton(
            DemoStrings.T("异步提交（防重入）", "Submit Async"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Send,
            Command = submitCommand
        };

        var cancelButton = new MacPushButton(
            DemoStrings.T("取消任务", "Cancel"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.XCircle,
            IsEnabled = false
        };
        cancelButton.Clicked += () =>
        {
            CaptureLifecycleState(out bool detachedNow);
            if (detachedNow)
                return;

            submitCommand.Cancel();
            statusChip.Text = DemoStrings.T("已取消执行", "Cancelled");
            resultLabel.Text = DemoStrings.T(
                "已通过 CancellationToken 协作取消正在执行的异步提交任务。",
                "Cooperatively cancelled the in-flight async submission via CancellationToken.");
            ctx.ToastManager.Show(
                DemoStrings.T("已取消异步提交。", "Async submission cancelled."),
                MacAlertSeverity.Info,
                2.0);
        };

        var testInvalidBtn = new MacPushButton(
            DemoStrings.T("模拟错误输入", "Test Invalid"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        testInvalidBtn.Clicked += () =>
        {
            emailInput.Text = "invalid-email@";
            form.ValidateAll();
            submitCommand.NotifyCanExecuteChanged();
        };

        var restoreValidBtn = new MacPushButton(
            DemoStrings.T("恢复有效示例", "Restore Valid"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        restoreValidBtn.Clicked += () =>
        {
            nameInput.Text = DemoStrings.T("林晓明", "Alex Chen");
            emailInput.Text = "alex.chen@macui.dev";
            form.ClearValidation();
            form.ResetDirty();
            statusChip.Text = DemoStrings.T("就绪 · 校验通过", "Ready · Valid");
            submitCommand.NotifyCanExecuteChanged();
        };

        void SyncRunningVisualState(bool running, bool resetIdleStatus = false)
        {
            cancelButton.IsEnabled = running;
            runningTag.Text = running ? "IsRunning: true" : "IsRunning: false";
            runningTag.TagColor = running ? MacTagColor.Orange : MacTagColor.Neutral;
            submitButton.Text = running
                ? DemoStrings.T("提交中...", "Submitting...")
                : DemoStrings.T("异步提交（防重入）", "Submit Async");
            if (running)
            {
                statusChip.Text = DemoStrings.T("异步执行中…", "Running Async...");
            }
            else if (resetIdleStatus)
            {
                statusChip.Text = form.IsValid
                    ? DemoStrings.T("就绪 · 校验通过", "Ready · Valid")
                    : DemoStrings.F("校验未通过 ({0})", "Invalid ({0})", form.Errors.Count);
            }
        }

        submitCommand.IsRunningChanged += running =>
        {
            int eventGeneration = CaptureLifecycleState(out bool detachedNow);
            if (detachedNow)
                return;

            MacDispatcher.Post(() =>
            {
                if (!IsLifecycleActive(eventGeneration))
                    return;

                SyncRunningVisualState(running);
            });
        };

        form.ValidationChanged += result =>
        {
            CaptureLifecycleState(out bool detachedNow);
            if (detachedNow)
                return;

            submitCommand.NotifyCanExecuteChanged();
            if (!submitCommand.IsRunning)
            {
                statusChip.Text = result.IsValid
                    ? DemoStrings.T("就绪 · 校验通过", "Ready · Valid")
                    : DemoStrings.F("校验未通过 ({0})", "Invalid ({0})", form.Errors.Count);
            }
        };

        form.DirtyChanged += dirty =>
        {
            CaptureLifecycleState(out bool detachedNow);
            if (detachedNow)
                return;

            dirtyTag.Text = dirty ? DemoStrings.T("已修改 (Dirty)", "Modified (Dirty)") : DemoStrings.T("未修改", "Clean");
            dirtyTag.TagColor = dirty ? MacTagColor.Blue : MacTagColor.Neutral;
        };

        var statusStrip = new MacGrid { ColumnSpacing = 10f };
        statusStrip.Columns.Add(MacGridLength.Star(1f));
        statusStrip.Columns.Add(MacGridLength.Auto);
        statusStrip.Rows.Add(MacGridLength.Auto);
        statusStrip.Add(
            new MacWrapPanel(MacOrientation.Horizontal, 6f, 6f).AddRange(
                new MacTag("MacForm", MacTagColor.Green, icon: MacIconGlyph.CheckCircle),
                dirtyTag,
                runningTag),
            0, 0);
        statusStrip.Add(statusChip, 0, 1);

        var actionsWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(submitButton, cancelButton, testInvalidBtn, restoreValidBtn);

        var formTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(
                statusStrip,
                form,
                actionsWrap,
                resultLabel),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        var card = new MacCard(
            DemoStrings.T("V0.5 表单校验与异步命令（MacForm + MacAsyncRelayCommand）", "V0.5 Live Form Validation & Async Command"),
            DemoStrings.T(
                "集成 MacFormField 必填/邮箱正则实时校验、提交按钮自动禁用，以及 MacAsyncRelayCommand 防重入与协作取消",
                "Combines MacFormField required/email regex live validation with MacAsyncRelayCommand IsRunning re-entrancy guard & cancellation"))
        {
            Content = formTile
        };

        card.DetachedFromVisualTree += () =>
        {
            CancellationTokenSource? ctsToCancel;
            lock (lifecycleSync)
            {
                isDetached = true;
                lifecycleGeneration++;
                ctsToCancel = pageLifecycleCts;
                pageLifecycleCts = null;
            }

            if (ctsToCancel != null)
            {
                try
                {
                    ctsToCancel.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
                finally
                {
                    ctsToCancel.Dispose();
                }
            }

            submitCommand.Cancel();
        };

        card.AttachedToVisualTree += () =>
        {
            bool wasDetached;
            CancellationTokenSource? oldCts = null;
            lock (lifecycleSync)
            {
                wasDetached = isDetached;
                isDetached = false;
                if (wasDetached || pageLifecycleCts == null || pageLifecycleCts.IsCancellationRequested)
                {
                    lifecycleGeneration++;
                    oldCts = pageLifecycleCts;
                    pageLifecycleCts = new CancellationTokenSource();
                }
            }

            oldCts?.Dispose();

            if (wasDetached)
            {
                SyncRunningVisualState(submitCommand.IsRunning, resetIdleStatus: true);
                submitCommand.NotifyCanExecuteChanged();
            }
        };

        return card;
    }

    // =========================================================================
    // V0.5 Showcase Card 4: MacScreen Multi-Monitor & Advanced Window Controls
    // =========================================================================
    private static MacElement BuildV05ScreenAndWindowControlsCard(DemoContext ctx)
    {
        bool syncingWindowControls = false;

        // --- Left Tile: MacScreen.AllScreens Multi-Monitor Topology ---
        var screensListPanel = new MacStackPanel(MacOrientation.Vertical, 8f);
        var screensFooterLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void PopulateScreenList()
        {
            screensListPanel.ClearChildren();
            IReadOnlyList<MacScreenInfo> screens = MacScreen.AllScreens;
            MacScreenInfo currentWindowScreen = MacScreen.FromWindow(ctx.Root.AttachedWindow);

            for (int i = 0; i < screens.Count; i++)
            {
                MacScreenInfo screen = screens[i];
                string displayName = string.IsNullOrWhiteSpace(screen.DeviceName)
                    ? DemoStrings.F("显示器 #{0}", "Display #{0}", i + 1)
                    : screen.DeviceName;

                bool isCurrent =
                    ctx.Root.AttachedWindow != null &&
                    string.Equals(screen.DeviceName, currentWindowScreen.DeviceName, StringComparison.OrdinalIgnoreCase) &&
                    screen.Bounds == currentWindowScreen.Bounds;

                var titleRow = new MacWrapPanel(MacOrientation.Horizontal, 6f, 4f);
                titleRow.Add(new MacLabel(displayName, MacTypographyRole.Subheadline)
                {
                    FontWeight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Center
                });

                if (screen.IsPrimary)
                    titleRow.Add(new MacTag(DemoStrings.T("主屏", "Primary"), MacTagColor.Green));
                if (isCurrent)
                    titleRow.Add(new MacTag(DemoStrings.T("当前窗口", "Current"), MacTagColor.Blue));

                string metricsText = DemoStrings.F(
                    "物理 {0}×{1} px · 逻辑 {2}×{3} DIP · {4:0.##}x DPI · {5} Hz",
                    "{0}×{1} px · {2}×{3} DIP · {4:0.##}x DPI · {5} Hz",
                    (int)Math.Round(screen.Bounds.Width),
                    (int)Math.Round(screen.Bounds.Height),
                    (int)Math.Round(screen.LogicalSize.Width),
                    (int)Math.Round(screen.LogicalSize.Height),
                    screen.DpiScale,
                    screen.RefreshRateHz);

                var rowGrid = new MacGrid { ColumnSpacing = 10f };
                rowGrid.Columns.Add(MacGridLength.Auto);
                rowGrid.Columns.Add(MacGridLength.Star(1f));
                rowGrid.Rows.Add(MacGridLength.Auto);
                rowGrid.Add(new GlyphBadgeBox(MacIconGlyph.Monitor, screen.IsPrimary), 0, 0);
                rowGrid.Add(
                    new MacStackPanel(MacOrientation.Vertical, 3f).AddRange(
                        titleRow,
                        new MacLabel(metricsText, MacTypographyRole.Caption1)
                        {
                            IsSecondary = true,
                            WordWrap = true
                        }),
                    0, 1);

                screensListPanel.Add(new ThemedSurfaceBox(rowGrid, cornerRadius: 8f, useSubtleTint: false)
                {
                    Padding = new MacThickness(10f, 8f)
                });
            }

            screensFooterLabel.Text = DemoStrings.F(
                "共检测到 {0} 台显示器（支持 Win32 Per-Monitor V2 与 Linux XRandR 实时拓扑）。",
                "Detected {0} monitor(s) via Win32 Per-Monitor V2 / Linux XRandR.",
                screens.Count);
        }

        var refreshScreensBtn = new MacPushButton(
            DemoStrings.T("刷新屏幕", "Refresh"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Refresh
        };

        var screenHeaderGrid = new MacGrid { ColumnSpacing = 8f };
        screenHeaderGrid.Columns.Add(MacGridLength.Star(1f));
        screenHeaderGrid.Columns.Add(MacGridLength.Auto);
        screenHeaderGrid.Rows.Add(MacGridLength.Auto);
        screenHeaderGrid.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(DemoStrings.T("多显示器信息", "Multi-Monitor Displays"), MacTypographyRole.Headline),
                new MacTag("MacScreen", MacTagColor.Blue, icon: MacIconGlyph.Monitor)),
            0, 0);
        screenHeaderGrid.Add(refreshScreensBtn, 0, 1);

        var screensTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                screenHeaderGrid,
                screensListPanel,
                screensFooterLabel),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Right Tile: Interactive IAdvancedWindowCapability Controls ---
        var topMostSwitch = new MacSwitch(
            ctx.Root.TopMost,
            DemoStrings.T("窗口置顶（TopMost）", "Always On Top (TopMost)"),
            ControlSize.Small);
        topMostSwitch.SnapAnimation();

        var fullscreenSwitch = new MacSwitch(
            ctx.Root.IsFullscreen,
            DemoStrings.T("无边框全屏（SetFullscreen）", "Borderless Fullscreen (SetFullscreen)"),
            ControlSize.Small);
        fullscreenSwitch.SnapAnimation();

        var canMinimizeSwitch = new MacSwitch(
            ctx.Root.CanMinimize,
            DemoStrings.T("允许最小化（CanMinimize）", "Allow Minimize"),
            ControlSize.Small);
        canMinimizeSwitch.SnapAnimation();

        var canMaximizeSwitch = new MacSwitch(
            ctx.Root.CanMaximize,
            DemoStrings.T("允许最大化（CanMaximize）", "Allow Maximize"),
            ControlSize.Small);
        canMaximizeSwitch.SnapAnimation();

        int initialOpacityPercent = MathHelper.Clamp((int)Math.Round(ctx.Root.WindowOpacity * 100f), 35, 100);
        var opacityReadout = new MacLabel(
            DemoStrings.F("窗口不透明度：{0}%", "Window Opacity: {0}%", initialOpacityPercent),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold,
            MinWidth = 128f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var opacitySlider = new MacSlider(35d, 100d, initialOpacityPercent)
        {
            ShowTicks = true,
            TickCount = 5
        };

        var windowStatusTag = new MacTag(
            DemoStrings.T("离屏模式", "Headless"),
            MacTagColor.Neutral,
            icon: MacIconGlyph.Pin);

        var windowStatusNote = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        IPlatformWindow? lastSyncedWindow = null;
        bool hasSyncedWindowState = false;

        void SyncAttachedWindowState(bool forceRefresh = false)
        {
            IPlatformWindow? attached = ctx.Root.AttachedWindow;
            bool windowChanged = !hasSyncedWindowState || !ReferenceEquals(lastSyncedWindow, attached);
            if (!windowChanged && !forceRefresh)
                return;

            lastSyncedWindow = attached;
            hasSyncedWindowState = true;

            bool hasAdvanced = attached is IAdvancedWindowCapability;
            windowStatusTag.Text = hasAdvanced
                ? DemoStrings.T("原生连接", "Live OS")
                : DemoStrings.T("离屏模式", "Headless");
            windowStatusTag.TagColor = hasAdvanced ? MacTagColor.Green : MacTagColor.Neutral;
            windowStatusNote.Text = hasAdvanced
                ? DemoStrings.T(
                    "已连接原生 IAdvancedWindowCapability，所有开关与不透明度实时作用于当前桌面窗口。",
                    "Connected to native IAdvancedWindowCapability — toggles and opacity apply live to this desktop window.")
                : DemoStrings.T(
                    "当前为离屏预览模式；在桌面窗口中运行时，所有控制将直接作用于原生 OS 窗口。",
                    "Running headless — when launched as a desktop window, all controls apply directly to the native OS window.");

            syncingWindowControls = true;
            try
            {
                topMostSwitch.IsOn = ctx.Root.TopMost;
                topMostSwitch.SnapAnimation();
                fullscreenSwitch.IsOn = ctx.Root.IsFullscreen;
                fullscreenSwitch.SnapAnimation();
                canMinimizeSwitch.IsOn = ctx.Root.CanMinimize;
                canMinimizeSwitch.SnapAnimation();
                canMaximizeSwitch.IsOn = ctx.Root.CanMaximize;
                canMaximizeSwitch.SnapAnimation();

                int opacityPercent = MathHelper.Clamp((int)Math.Round(ctx.Root.WindowOpacity * 100f), 35, 100);
                opacitySlider.Value = opacityPercent;
                opacityReadout.Text = DemoStrings.F("窗口不透明度：{0}%", "Window Opacity: {0}%", opacityPercent);
            }
            finally
            {
                syncingWindowControls = false;
            }

            PopulateScreenList();
        }

        SyncAttachedWindowState(forceRefresh: true);

        refreshScreensBtn.Clicked += () =>
        {
            SyncAttachedWindowState(forceRefresh: true);
            ctx.ToastManager.Show(
                DemoStrings.F("已刷新显示器列表：共 {0} 台。", "Refreshed displays: {0} detected.", MacScreen.AllScreens.Count),
                MacAlertSeverity.Info,
                2.0);
        };

        topMostSwitch.Toggled += isOn =>
        {
            if (syncingWindowControls)
                return;

            ctx.Root.TopMost = isOn;
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("窗口已设为置顶（Always On Top）。", "Window set to Always On Top.")
                    : DemoStrings.T("已取消窗口置顶。", "Window Always On Top disabled."),
                MacAlertSeverity.Info,
                2.0);
        };

        fullscreenSwitch.Toggled += isOn =>
        {
            if (syncingWindowControls)
                return;

            ctx.Root.SetFullscreen(isOn);
            ctx.ToastManager.Show(
                ctx.Root.AttachedWindow is IAdvancedWindowCapability
                    ? (isOn
                        ? DemoStrings.T("已切换至无边框显示器全屏模式。", "Entered borderless monitor fullscreen.")
                        : DemoStrings.T("已退出全屏并恢复窗口尺寸。", "Exited borderless fullscreen."))
                    : DemoStrings.T("全屏切换仅在桌面窗口模式下生效。", "Fullscreen requires an interactive desktop window."),
                MacAlertSeverity.Info,
                2.2);
        };

        canMinimizeSwitch.Toggled += isOn =>
        {
            if (syncingWindowControls)
                return;

            ctx.Root.CanMinimize = isOn;
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("已启用窗口最小化按钮。", "Window minimize enabled.")
                    : DemoStrings.T("已禁用窗口最小化按钮。", "Window minimize disabled."),
                MacAlertSeverity.Info,
                1.8);
        };

        canMaximizeSwitch.Toggled += isOn =>
        {
            if (syncingWindowControls)
                return;

            ctx.Root.CanMaximize = isOn;
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("已启用窗口最大化按钮。", "Window maximize enabled.")
                    : DemoStrings.T("已禁用窗口最大化按钮。", "Window maximize disabled."),
                MacAlertSeverity.Info,
                1.8);
        };

        opacitySlider.ValueChanged += val =>
        {
            int pct = MathHelper.Clamp((int)Math.Round(val), 35, 100);
            opacityReadout.Text = DemoStrings.F("窗口不透明度：{0}%", "Window Opacity: {0}%", pct);
            if (syncingWindowControls)
                return;

            ctx.Root.WindowOpacity = pct / 100f;
        };

        var resetWindowBtn = new MacPushButton(
            DemoStrings.T("恢复默认窗口状态", "Reset Window State"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Refresh
        };
        resetWindowBtn.Clicked += () =>
        {
            syncingWindowControls = true;
            try
            {
                ctx.Root.TopMost = false;
                if (ctx.Root.IsFullscreen)
                    ctx.Root.SetFullscreen(false);
                ctx.Root.CanMinimize = true;
                ctx.Root.CanMaximize = true;
                ctx.Root.WindowOpacity = 1f;

                topMostSwitch.IsOn = false;
                fullscreenSwitch.IsOn = false;
                canMinimizeSwitch.IsOn = true;
                canMaximizeSwitch.IsOn = true;
                opacitySlider.Value = 100d;
                opacityReadout.Text = DemoStrings.F("窗口不透明度：{0}%", "Window Opacity: {0}%", 100);
            }
            finally
            {
                syncingWindowControls = false;
            }

            ctx.ToastManager.Success(DemoStrings.T("已恢复默认窗口置顶、全屏与 100% 不透明度。", "Restored default window TopMost, fullscreen, and 100% opacity."));
        };

        var opacityRowGrid = new MacGrid { ColumnSpacing = 10f };
        opacityRowGrid.Columns.Add(MacGridLength.Auto);
        opacityRowGrid.Columns.Add(MacGridLength.Star(1f));
        opacityRowGrid.Rows.Add(MacGridLength.Auto);
        opacityRowGrid.Add(opacityReadout, 0, 0);
        opacityRowGrid.Add(opacitySlider, 0, 1);

        var windowControlsTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("高级窗口控制", "Advanced Window Controls"), MacTypographyRole.Headline),
                    windowStatusTag),
                topMostSwitch,
                fullscreenSwitch,
                new MacWrapPanel(MacOrientation.Horizontal, 14f, 6f).AddRange(canMinimizeSwitch, canMaximizeSwitch),
                opacityRowGrid,
                new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f).AddRange(resetWindowBtn),
                windowStatusNote),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        var card = new AttachedWindowAwareCard(
            DemoStrings.T("V0.5 多显示器拓扑与高级窗口控制", "V0.5 Multi-Monitor & Advanced Window Controls"),
            DemoStrings.T(
                "实时展示 MacScreen.AllScreens 物理/逻辑分辨率、DPI 缩放与刷新率，并提供 TopMost、无边框全屏与窗口透明度实时控制",
                "Inspect live MacScreen.AllScreens resolution, DPI scale, and refresh Hz, plus interactive TopMost, SetFullscreen, and WindowOpacity controls"),
            () => SyncAttachedWindowState(forceRefresh: false))
        {
            Content = DemoChrome.CreateTwoColumnGrid(screensTile, windowControlsTile, 14f)
        };

        card.AttachedToVisualTree += () => SyncAttachedWindowState(forceRefresh: ctx.Root.AttachedWindow != null);

        WindowRefreshSlots.GetValue(ctx.Root, _ => new AttachedWindowRefreshSlot()).Refresh =
            () => SyncAttachedWindowState(forceRefresh: true);

        return card;
    }

    // =========================================================================
    // Section -1: V0.3 Transition Animation Studio (Interactive Lab)
    // =========================================================================
    private static MacElement BuildTransitionAnimationStudioCard(DemoContext ctx)
    {
        bool syncingStudio = false;

        // --- 4 Vivid macOS Showcase Cards for the Live Transition Preview Stage ---
        MacElement[] stageCards =
        {
            BuildShowcaseStageSlide(
                stepBadge: "01",
                title: DemoStrings.T("经典 Sequoia 磨砂", "Classic Sequoia Frosted"),
                description: DemoStrings.T(
                    "经典 macOS Sequoia 分层磨砂质感、像素级清晰边界与标准桌面控件密度。",
                    "Authentic macOS Sequoia frosted surface hierarchy, crisp hairlines, and balanced desktop density."),
                chipA: DemoStrings.T("macOS Sequoia", "macOS Sequoia"),
                chipB: DemoStrings.T("像素对齐 · 2x 高清", "Pixel-Snapped · 2x"),
                presetIconName: nameof(MacSvgPresets.Layers),
                gradStart: MacColor.FromHex("#172554"),
                gradMid: MacColor.FromHex("#2563EB"),
                gradEnd: MacColor.FromHex("#06B6D4"),
                orbColor: MacColor.FromHex("#38BDF8")),

            BuildShowcaseStageSlide(
                stepBadge: "02",
                title: DemoStrings.T("macOS 26 液态玻璃", "macOS 26 Liquid Glass"),
                description: DemoStrings.T(
                    "高光折射玻璃边框、自适应毛玻璃胶囊按钮与柔和通透的沉浸层次。",
                    "Specular glass rim refraction, translucent pill capsules, and adaptive frosted vibrancy."),
                chipA: DemoStrings.T("Tahoe 液态玻璃", "Tahoe Liquid Glass"),
                chipB: DemoStrings.T("动态折射高光", "Specular Rim"),
                presetIconName: nameof(MacSvgPresets.Sparkles),
                gradStart: MacColor.FromHex("#3B0764"),
                gradMid: MacColor.FromHex("#9333EA"),
                gradEnd: MacColor.FromHex("#EC4899"),
                orbColor: MacColor.FromHex("#F472B6")),

            BuildShowcaseStageSlide(
                stepBadge: "03",
                title: DemoStrings.T("OKLCH 动态色彩", "OKLCH Dynamic Color"),
                description: DemoStrings.T(
                    "感知均匀的 OKLCH 色彩体系，8 套苹果强调色与浅色/深色平滑淡入联动。",
                    "Perceptually uniform OKLCH color tokens driving 8 Apple accents and smooth Light/Dark fades."),
                chipA: DemoStrings.T("8 套系统强调色", "8 Apple Accents"),
                chipB: DemoStrings.T("主题平滑过渡", "Smooth Theme Veil"),
                presetIconName: nameof(MacSvgPresets.Palette),
                gradStart: MacColor.FromHex("#064E3B"),
                gradMid: MacColor.FromHex("#059669"),
                gradEnd: MacColor.FromHex("#F59E0B"),
                orbColor: MacColor.FromHex("#34D399")),

            BuildShowcaseStageSlide(
                stepBadge: "04",
                title: DemoStrings.T("Skia 120fps 引擎", "Skia 120fps Engine"),
                description: DemoStrings.T(
                    "硬件加速 SaveLayer 合成、弹簧物理缓动曲线，并自动尊重减弱动态无障碍设置。",
                    "Hardware-accelerated SaveLayer compositing, spring easing curves, and Reduce Motion awareness."),
                chipA: DemoStrings.T("GPU 离屏合成", "GPU SaveLayer"),
                chipB: DemoStrings.T("苹果弹簧曲线", "Apple Spring Curves"),
                presetIconName: nameof(MacSvgPresets.Bolt),
                gradStart: MacColor.FromHex("#0F172A"),
                gradMid: MacColor.FromHex("#1E3A5F"),
                gradEnd: MacColor.FromHex("#0EA5E9"),
                orbColor: MacColor.FromHex("#22D3EE"))
        };

        int stageIndex = 0;
        var previewStage = new MacTransitionContentControl(stageCards[0])
        {
            FollowGlobalConfig = true,
            Height = 192f,
            TransitionDistance = 46f
        };

        string FormatActiveReadout(MacPageTransitionKind kind, double durationSeconds, bool reduceMotion)
        {
            int ms = MathHelper.Clamp((int)Math.Round(durationSeconds * 1000.0), 60, 1500);
            string modeName = ShowcaseWindowFactory.GetTransitionDisplayName(kind, compact: true);
            if (reduceMotion)
            {
                return DemoStrings.F(
                    "{0} · {1} ms · 减弱动态",
                    "{0} · {1} ms · Reduce Motion",
                    modeName,
                    ms);
            }

            return DemoStrings.F(
                "{0} · {1} ms",
                "{0} · {1} ms",
                modeName,
                ms);
        }

        var modeStatusChip = new MacTag(
            FormatActiveReadout(MacConfig.DefaultPageTransition, MacConfig.PageTransitionDurationSeconds, MacConfig.ReduceMotion),
            MacTagColor.Blue,
            icon: MacIconGlyph.Sparkles);

        var slideCounterChip = new DemoChrome.StatusChip("1 / 4", highlight: false);

        // --- Row 1: 8-Mode One-Click Transition Picker ---
        var pickerHeaderRow = new MacGrid { ColumnSpacing = 10f };
        pickerHeaderRow.Columns.Add(MacGridLength.Star(1f));
        pickerHeaderRow.Columns.Add(MacGridLength.Auto);
        pickerHeaderRow.Rows.Add(MacGridLength.Auto);

        pickerHeaderRow.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(DemoStrings.T("8 种页面切换过渡模式（一键应用并实时预览）", "8 Page Transition Modes (One-Click Apply & Live Preview)"), MacTypographyRole.Headline),
                new MacTag("V0.3", MacTagColor.Purple, icon: MacIconGlyph.Sparkles)),
            0, 0);
        pickerHeaderRow.Add(modeStatusChip, 0, 1);

        var modeButtons = new List<(MacPageTransitionKind Kind, MacPushButton Button)>(ShowcaseWindowFactory.AllPageTransitions.Count);
        var modePillWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);

        void RefreshModeButtonStyles(MacPageTransitionKind activeKind)
        {
            for (int i = 0; i < modeButtons.Count; i++)
            {
                bool isActive = modeButtons[i].Kind == activeKind;
                modeButtons[i].Button.Variant = isActive ? MacButtonVariant.Primary : MacButtonVariant.Secondary;
            }
        }

        void StepPreviewStage(int delta, MacPageTransitionKind? explicitKind = null)
        {
            stageIndex = (stageIndex + delta + stageCards.Length) % stageCards.Length;
            MacTransitionDirection direction = delta >= 0
                ? MacTransitionDirection.Forward
                : MacTransitionDirection.Backward;
            slideCounterChip.Text = $"{stageIndex + 1} / {stageCards.Length}";
            previewStage.TransitionTo(
                stageCards[stageIndex],
                direction,
                overrideTransition: explicitKind,
                overrideDurationSeconds: MacConfig.PageTransitionDurationSeconds);
        }

        for (int i = 0; i < ShowcaseWindowFactory.AllPageTransitions.Count; i++)
        {
            MacPageTransitionKind kind = ShowcaseWindowFactory.AllPageTransitions[i];
            bool isSelected = kind == MacConfig.DefaultPageTransition;
            var pillBtn = new MacPushButton(
                ShowcaseWindowFactory.GetTransitionDisplayName(kind, compact: true),
                isSelected ? MacButtonVariant.Primary : MacButtonVariant.Secondary,
                ControlSize.Small);

            pillBtn.Clicked += () =>
            {
                MacConfig.SetPageTransition(kind);
                RefreshModeButtonStyles(kind);
                modeStatusChip.Text = FormatActiveReadout(kind, MacConfig.PageTransitionDurationSeconds, MacConfig.ReduceMotion);
                StepPreviewStage(+1, explicitKind: kind);
            };

            modeButtons.Add((kind, pillBtn));
            modePillWrap.Add(pillBtn);
        }

        // --- Row 2: Live Stage Frame + Transport & Duration Controls ---
        var prevStageBtn = new MacPushButton(
            DemoStrings.T("← 上一页", "← Prev"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        prevStageBtn.Clicked += () => StepPreviewStage(-1);

        var nextStageBtn = new MacPushButton(
            DemoStrings.T("下一页 →", "Next →"),
            MacButtonVariant.Primary,
            ControlSize.Small);
        nextStageBtn.Clicked += () => StepPreviewStage(+1);

        var transportGroup = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(prevStageBtn, slideCounterChip, nextStageBtn);

        int initialDurationMs = MathHelper.Clamp((int)Math.Round(MacConfig.PageTransitionDurationSeconds * 1000.0), 120, 650);
        var stageDurationLabel = new MacLabel(
            DemoStrings.F("过渡时长：{0} ms", "Duration: {0} ms", initialDurationMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold,
            MinWidth = 112f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var stageDurationSlider = new MacSlider(120d, 650d, initialDurationMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        stageDurationSlider.ValueChanged += v =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(v), 120, 650);
            stageDurationLabel.Text = DemoStrings.F("过渡时长：{0} ms", "Duration: {0} ms", ms);
            modeStatusChip.Text = FormatActiveReadout(MacConfig.DefaultPageTransition, ms / 1000.0, MacConfig.ReduceMotion);
            if (syncingStudio)
                return;

            MacConfig.SetPageTransition(MacConfig.DefaultPageTransition, ms / 1000.0);
        };

        var durationControlGrid = new MacGrid { ColumnSpacing = 10f };
        durationControlGrid.Columns.Add(MacGridLength.Auto);
        durationControlGrid.Columns.Add(MacGridLength.Star(1f));
        durationControlGrid.Rows.Add(MacGridLength.Auto);
        durationControlGrid.Add(stageDurationLabel, 0, 0);
        durationControlGrid.Add(stageDurationSlider, 0, 1);

        var transportStripGrid = new MacGrid { ColumnSpacing = 18f };
        transportStripGrid.Columns.Add(MacGridLength.Auto);
        transportStripGrid.Columns.Add(MacGridLength.Star(1f));
        transportStripGrid.Rows.Add(MacGridLength.Auto);
        transportStripGrid.Add(transportGroup, 0, 0);
        transportStripGrid.Add(durationControlGrid, 0, 1);

        var stageFrame = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                previewStage,
                transportStripGrid),
            cornerRadius: 12f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(12f, 12f)
        };

        // --- Row 3: Other Transition Previews (Modal Pop / Sheet Slide / Theme Fade) + Mini 3-Tab MacTabView ---
        var modalPopBtn = new MacPushButton(
            DemoStrings.T("弹窗微缩放预览", "Modal Pop"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        modalPopBtn.Clicked += () =>
        {
            bool shown = MacModal.Confirm(
                title: DemoStrings.T("弹窗微缩放动画预览", "Modal Spring-Pop Preview"),
                message: DemoStrings.T(
                    "弹窗打开时以苹果弹簧微缩放（0.94 → 1.0）平滑弹入，关闭时柔和淡出。",
                    "Modals enter with a crisp 0.94 → 1.0 Apple spring-pop and fade out cleanly on dismiss."),
                onConfirm: () => ctx.ToastManager.Success(
                    DemoStrings.T("已确认弹窗微缩放过渡预览。", "Modal spring-pop preview confirmed.")),
                confirmText: DemoStrings.T("知道了", "Got It"),
                cancelText: DemoStrings.T("关闭", "Close"));

            if (!shown)
                ctx.ShowDemoAlert();
        };

        var sheetSlideBtn = new MacPushButton(
            DemoStrings.T("顶部 Sheet 滑出", "Sheet Slide"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Layers
        };
        sheetSlideBtn.Clicked += () =>
        {
            var sheetPreviewBody = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacLabel(
                    DemoStrings.T(
                        "顶部附加 Sheet 采用 macOS 原生下滑入场与上滑收起曲线，并在关闭后自动清理叠加层。",
                        "Top-attached sheets glide down smoothly on entry and slide back up cleanly when dismissed."),
                    MacTypographyRole.Body)
                {
                    IsSecondary = true,
                    WordWrap = true
                },
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacTag(DemoStrings.T("顶部下滑进入", "Slide Down Enter"), MacTagColor.Blue),
                    new MacTag(DemoStrings.T("上滑柔和收起", "Slide Up Exit"), MacTagColor.Purple)));

            bool shown = MacModal.ShowSheet(
                title: DemoStrings.T("顶部 Sheet 滑出动画", "Sheet Slide Transition"),
                content: sheetPreviewBody,
                subtitle: DemoStrings.T("支持键盘 Esc 与点击按钮平滑收起", "Press Esc or click a button to dismiss smoothly"),
                onConfirm: () => ctx.ToastManager.Success(
                    DemoStrings.T("已完成顶部 Sheet 滑出过渡演示。", "Sheet slide transition previewed.")),
                confirmText: DemoStrings.T("完成", "Done"),
                cancelText: DemoStrings.T("取消", "Cancel"));

            if (!shown)
                ctx.ShowDemoSheet();
        };

        var themeFadeBtn = new MacPushButton(
            DemoStrings.T("切换浅色/深色过渡", "Theme Fade"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Moon
        };
        themeFadeBtn.Clicked += () =>
        {
            MacThemeMode before = ctx.Root.Theme.Mode;
            MacConfig.ToggleDarkMode();
            if (ctx.Root.Theme.Mode == before)
                ctx.Root.Theme = ctx.Root.Theme.WithMode(before == MacThemeMode.Dark ? MacThemeMode.Light : MacThemeMode.Dark);
        };

        var reduceMotionInlineSwitch = new MacSwitch(
            MacConfig.ReduceMotion,
            DemoStrings.T("减弱动态效果（无障碍即时切换）", "Reduce Motion (instant transitions)"),
            ControlSize.Small);
        reduceMotionInlineSwitch.SnapAnimation();
        reduceMotionInlineSwitch.Toggled += isOn =>
        {
            if (syncingStudio)
                return;

            MacConfig.ReduceMotion = isOn;
        };

        var overlaysTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("弹窗、Sheet 与主题过渡", "Modal, Sheet & Theme Transitions"), MacTypographyRole.Headline),
                    new MacTag(DemoStrings.T("实时触发", "Interactive"), MacTagColor.Green)),
                new MacLabel(
                    DemoStrings.T(
                        "一站式体验对话框微缩放弹入、顶部 Sheet 滑出收起，以及浅色/深色切换时的平滑遮罩淡出。",
                        "Test modal spring-pop entrance, top Sheet slide-down/up choreography, and smooth Light/Dark theme veil fades."),
                    MacTypographyRole.Caption1)
                {
                    IsSecondary = true,
                    WordWrap = true
                },
                new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f).AddRange(modalPopBtn, sheetSlideBtn, themeFadeBtn),
                reduceMotionInlineSwitch),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Right Tile: Mini 3-Tab MacTabView with SlideHorizontal ---
        MacElement BuildMiniTabPane(string badgeText, MacTagColor badgeColor, string heading, string body) =>
            new ThemedSurfaceBox(
                new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
                    new MacStackPanel(MacOrientation.Horizontal, 8f)
                    {
                        VerticalChildAlignment = MacVerticalAlignment.Center
                    }.AddRange(
                        new MacLabel(heading, MacTypographyRole.Subheadline) { FontWeight = MacFontWeight.SemiBold },
                        new MacTag(badgeText, badgeColor)),
                    new MacLabel(body, MacTypographyRole.Caption1)
                    {
                        IsSecondary = true,
                        WordWrap = true
                    }),
                cornerRadius: 9f,
                useSubtleTint: false)
            {
                Padding = new MacThickness(12f, 10f)
            };

        var miniTabView = new MacTabView
        {
            ContentTransition = MacPageTransitionKind.SlideHorizontal,
            TransitionDurationSeconds = 0.24,
            CenterHeader = false,
            HeaderSpacing = 10f
        };
        miniTabView
            .AddTab(
                "tab-slide",
                DemoStrings.T("方向滑动", "Slide"),
                BuildMiniTabPane(
                    DemoStrings.T("左右感知", "Directional"),
                    MacTagColor.Blue,
                    DemoStrings.T("分段滑块与内容同步左右滑动", "Synchronized Pill + Horizontal Content Slide"),
                    DemoStrings.T(
                        "点击右侧标签内容向左推进，返回左侧标签自动反向滑回，与苹果分段控制器弹簧滑块保持一致节奏。",
                        "Advancing right slides forward while stepping back reverses direction, perfectly matching the segmented spring pill.")))
            .AddTab(
                "tab-spring",
                DemoStrings.T("弹簧曲线", "Spring"),
                BuildMiniTabPane(
                    DemoStrings.T("弹性回弹", "EaseOutBack"),
                    MacTagColor.Purple,
                    DemoStrings.T("零卡顿 120fps 缓动与快速连点安全", "120fps Easing & Rapid-Click Safe"),
                    DemoStrings.T(
                        "在动画尚未结束时连续切换标签或侧栏页面，旧页面立即安全卸载，绝不产生重叠残影。",
                        "Rapidly switching tabs or sidebar pages mid-flight cleanly disposes the prior exiting view with zero overlap.")))
            .AddTab(
                "tab-a11y",
                DemoStrings.T("无障碍", "A11y"),
                BuildMiniTabPane(
                    DemoStrings.T("减弱动态", "ReduceMotion"),
                    MacTagColor.Green,
                    DemoStrings.T("自动遵循全局减弱动态与导出快照对齐", "Respects Reduce Motion & Snapshot Safety"),
                    DemoStrings.T(
                        "开启减弱动态或导出离屏 2x 截图时自动瞬间定帧，保障阅读舒适度与截图零半透明残帧。",
                        "Snaps instantaneously when Reduce Motion is active or during headless 2x PNG snapshot exports.")));
        miniTabView.SnapAnimation();

        var tabTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("标签页滑动联动", "Tab View Slide Sync"), MacTypographyRole.Headline),
                    new MacTag(DemoStrings.T("水平滑动", "SlideHorizontal"), MacTagColor.Purple)),
                miniTabView),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Sync Studio Controls with Settings Drawer / Overview / Global MacConfig ---
        ShowcaseWindowFactory.RegisterTransitionSync(ctx, (kind, durationSeconds) =>
        {
            if (syncingStudio)
                return;

            syncingStudio = true;
            try
            {
                RefreshModeButtonStyles(kind);
                int ms = MathHelper.Clamp((int)Math.Round(durationSeconds * 1000.0), 120, 650);
                stageDurationSlider.Value = ms;
                stageDurationLabel.Text = DemoStrings.F("过渡时长：{0} ms", "Duration: {0} ms", ms);
                modeStatusChip.Text = FormatActiveReadout(kind, durationSeconds, MacConfig.ReduceMotion);
            }
            finally
            {
                syncingStudio = false;
            }
        });

        ShowcaseWindowFactory.RegisterReduceMotionSync(ctx, reduceMotion =>
        {
            if (syncingStudio)
                return;

            syncingStudio = true;
            try
            {
                reduceMotionInlineSwitch.IsOn = reduceMotion;
                modeStatusChip.Text = FormatActiveReadout(
                    MacConfig.DefaultPageTransition,
                    MacConfig.PageTransitionDurationSeconds,
                    reduceMotion);
            }
            finally
            {
                syncingStudio = false;
            }
        });

        var studioBody = new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(
            pickerHeaderRow,
            modePillWrap,
            stageFrame,
            DemoChrome.CreateTwoColumnGrid(overlaysTile, tabTile, 14f));

        return new MacCard(
            DemoStrings.T("过渡动画预览实验室", "Transition Animation Studio"),
            DemoStrings.T(
                "一键切换全部 8 种页面过渡动效并即时同步至左侧 14 个页面，同时预览弹窗、Sheet、主题淡入与标签滑动",
                "Test all 8 page transitions live (synced to all 14 sidebar pages), plus modal pop, Sheet slide, theme fade & tab transitions"))
        {
            Content = studioBody
        };
    }

    // =========================================================================
    // Section -0.5: Window Minimize (6 Modes) & Fullscreen/Maximize (6 Modes)
    // =========================================================================
    private static MacElement BuildWindowMinimizeAndMaximizeCard(DemoContext ctx)
    {
        bool syncingWindowTransitions = false;

        // --- Part 1: 6 Minimize Effects ---
        static string FormatMinimizeStatus(MacWindowMinimizeEffect effect, int durationMs) =>
            DemoStrings.F(
                "{0} · {1} ms",
                "{0} · {1} ms",
                ShowcaseWindowFactory.GetMinimizeEffectDisplayName(effect, compact: true),
                MathHelper.Clamp(durationMs, 120, 800));

        var minimizeStatusTag = new MacTag(
            FormatMinimizeStatus(MacConfig.MinimizeEffect, MacConfig.MinimizeDurationMs),
            MacTagColor.Purple,
            icon: MacIconGlyph.Sparkles);

        var minimizeHeaderGrid = new MacGrid { ColumnSpacing = 10f };
        minimizeHeaderGrid.Columns.Add(MacGridLength.Star(1f));
        minimizeHeaderGrid.Columns.Add(MacGridLength.Auto);
        minimizeHeaderGrid.Rows.Add(MacGridLength.Auto);
        minimizeHeaderGrid.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(DemoStrings.T("最小化动画选择器（6 种一键切换）", "Minimize Effect Selector (6 Modes)"), MacTypographyRole.Headline),
                new MacTag(DemoStrings.T("最小化 / 还原", "Minimize / Restore"), MacTagColor.Purple)),
            0, 0);
        minimizeHeaderGrid.Add(minimizeStatusTag, 0, 1);

        var minimizeButtons = new List<(MacWindowMinimizeEffect Effect, MacPushButton Button)>(ShowcaseWindowFactory.AllMinimizeEffects.Count);
        var minimizePillWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);

        void RefreshMinimizePillStyles(MacWindowMinimizeEffect active)
        {
            for (int i = 0; i < minimizeButtons.Count; i++)
            {
                bool isActive = minimizeButtons[i].Effect == active;
                minimizeButtons[i].Button.Variant = isActive ? MacButtonVariant.Primary : MacButtonVariant.Secondary;
            }
        }

        for (int i = 0; i < ShowcaseWindowFactory.AllMinimizeEffects.Count; i++)
        {
            MacWindowMinimizeEffect effect = ShowcaseWindowFactory.AllMinimizeEffects[i];
            bool isSelected = effect == MacConfig.MinimizeEffect;
            var pillBtn = new MacPushButton(
                ShowcaseWindowFactory.GetMinimizeEffectDisplayName(effect),
                isSelected ? MacButtonVariant.Primary : MacButtonVariant.Secondary,
                ControlSize.Small);

            pillBtn.Clicked += () =>
            {
                MacConfig.SetMinimizeEffect(effect);
                RefreshMinimizePillStyles(effect);
                minimizeStatusTag.Text = FormatMinimizeStatus(effect, MacConfig.MinimizeDurationMs);
                ctx.ToastManager.Show(
                    DemoStrings.F("窗口最小化动画已切换为：{0}", "Window minimize effect set to: {0}", ShowcaseWindowFactory.GetMinimizeEffectDisplayName(effect)),
                    MacAlertSeverity.Info,
                    2.2);
            };

            minimizeButtons.Add((effect, pillBtn));
            minimizePillWrap.Add(pillBtn);
        }

        int initialMinMs = MathHelper.Clamp(MacConfig.MinimizeDurationMs, 120, 800);
        var minimizeDurationReadout = new MacLabel(
            DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", initialMinMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold,
            MinWidth = 112f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var minimizeDurationSlider = new MacSlider(120d, 800d, initialMinMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        minimizeDurationSlider.ValueChanged += v =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(v), 120, 800);
            minimizeDurationReadout.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
            minimizeStatusTag.Text = FormatMinimizeStatus(MacConfig.MinimizeEffect, ms);
            if (syncingWindowTransitions)
                return;

            MacConfig.SetMinimizeEffect(MacConfig.MinimizeEffect, ms);
        };

        var previewMinBtn = new MacPushButton(
            DemoStrings.T("预览最小化效果", "Preview Minimize"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewMinBtn.Clicked += () => ShowcaseWindowFactory.PlayMinimizeEffectPreview(ctx);

        var minimizeControlRow = new MacGrid { ColumnSpacing = 12f };
        minimizeControlRow.Columns.Add(MacGridLength.Auto);
        minimizeControlRow.Columns.Add(MacGridLength.Star(1f));
        minimizeControlRow.Columns.Add(MacGridLength.Auto);
        minimizeControlRow.Rows.Add(MacGridLength.Auto);
        minimizeControlRow.Add(minimizeDurationReadout, 0, 0);
        minimizeControlRow.Add(minimizeDurationSlider, 0, 1);
        minimizeControlRow.Add(previewMinBtn, 0, 2);

        var minimizeBox = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                minimizeHeaderGrid,
                minimizePillWrap,
                minimizeControlRow),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Part 2: 6 Fullscreen / Maximize Effects ---
        static string FormatMaximizeStatus(MacWindowMaximizeEffect effect, int durationMs) =>
            DemoStrings.F(
                "{0} · {1} ms",
                "{0} · {1} ms",
                ShowcaseWindowFactory.GetMaximizeEffectDisplayName(effect, compact: true),
                MathHelper.Clamp(durationMs, 120, 650));

        var maximizeStatusTag = new MacTag(
            FormatMaximizeStatus(MacConfig.MaximizeEffect, MacConfig.MaximizeDurationMs),
            MacTagColor.Green,
            icon: MacIconGlyph.Sparkles);

        var maximizeHeaderGrid = new MacGrid { ColumnSpacing = 10f };
        maximizeHeaderGrid.Columns.Add(MacGridLength.Star(1f));
        maximizeHeaderGrid.Columns.Add(MacGridLength.Auto);
        maximizeHeaderGrid.Rows.Add(MacGridLength.Auto);
        maximizeHeaderGrid.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(DemoStrings.T("全屏 / 最大化动画选择器（6 种一键切换）", "Fullscreen & Maximize Selector (6 Modes)"), MacTypographyRole.Headline),
                new MacTag(DemoStrings.T("双帧丝滑形变", "Dual-Snapshot"), MacTagColor.Green)),
            0, 0);
        maximizeHeaderGrid.Add(maximizeStatusTag, 0, 1);

        var maximizeButtons = new List<(MacWindowMaximizeEffect Effect, MacPushButton Button)>(ShowcaseWindowFactory.AllMaximizeEffects.Count);
        var maximizePillWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);

        void RefreshMaximizePillStyles(MacWindowMaximizeEffect active)
        {
            for (int i = 0; i < maximizeButtons.Count; i++)
            {
                bool isActive = maximizeButtons[i].Effect == active;
                maximizeButtons[i].Button.Variant = isActive ? MacButtonVariant.Primary : MacButtonVariant.Secondary;
            }
        }

        for (int i = 0; i < ShowcaseWindowFactory.AllMaximizeEffects.Count; i++)
        {
            MacWindowMaximizeEffect effect = ShowcaseWindowFactory.AllMaximizeEffects[i];
            bool isSelected = effect == MacConfig.MaximizeEffect;
            var pillBtn = new MacPushButton(
                ShowcaseWindowFactory.GetMaximizeEffectDisplayName(effect),
                isSelected ? MacButtonVariant.Primary : MacButtonVariant.Secondary,
                ControlSize.Small);

            pillBtn.Clicked += () =>
            {
                MacConfig.SetMaximizeEffect(effect);
                RefreshMaximizePillStyles(effect);
                maximizeStatusTag.Text = FormatMaximizeStatus(effect, MacConfig.MaximizeDurationMs);
                ctx.ToastManager.Show(
                    DemoStrings.F("全屏 / 最大化动画已切换为：{0}", "Fullscreen/maximize effect set to: {0}", ShowcaseWindowFactory.GetMaximizeEffectDisplayName(effect)),
                    MacAlertSeverity.Info,
                    2.2);
            };

            maximizeButtons.Add((effect, pillBtn));
            maximizePillWrap.Add(pillBtn);
        }

        int initialMaxMs = MathHelper.Clamp(MacConfig.MaximizeDurationMs, 120, 650);
        var maximizeDurationReadout = new MacLabel(
            DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", initialMaxMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold,
            MinWidth = 112f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var maximizeDurationSlider = new MacSlider(120d, 650d, initialMaxMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        maximizeDurationSlider.ValueChanged += v =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(v), 120, 650);
            maximizeDurationReadout.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
            maximizeStatusTag.Text = FormatMaximizeStatus(MacConfig.MaximizeEffect, ms);
            if (syncingWindowTransitions)
                return;

            MacConfig.SetMaximizeEffect(MacConfig.MaximizeEffect, ms);
        };

        var previewMaxBtn = new MacPushButton(
            DemoStrings.T("预览全屏动画", "Preview Maximize"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewMaxBtn.Clicked += () => ShowcaseWindowFactory.PlayMaximizeEffectPreview(ctx);

        var toggleMaxBtn = new MacPushButton(
            DemoStrings.T("直接切换全屏", "Toggle Maximize"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Layers
        };
        toggleMaxBtn.Clicked += () => ShowcaseWindowFactory.ToggleWindowMaximize(ctx);

        var maximizeActionStack = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(previewMaxBtn, toggleMaxBtn);

        var maximizeControlRow = new MacGrid { ColumnSpacing = 12f };
        maximizeControlRow.Columns.Add(MacGridLength.Auto);
        maximizeControlRow.Columns.Add(MacGridLength.Star(1f));
        maximizeControlRow.Columns.Add(MacGridLength.Auto);
        maximizeControlRow.Rows.Add(MacGridLength.Auto);
        maximizeControlRow.Add(maximizeDurationReadout, 0, 0);
        maximizeControlRow.Add(maximizeDurationSlider, 0, 1);
        maximizeControlRow.Add(maximizeActionStack, 0, 2);

        var maximizeBox = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                maximizeHeaderGrid,
                maximizePillWrap,
                maximizeControlRow),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Live bidirectional sync with Settings Drawer, OverviewPage & MacConfig ---
        ShowcaseWindowFactory.RegisterMinimizeEffectSync(ctx, (effect, durationMs) =>
        {
            if (syncingWindowTransitions)
                return;

            syncingWindowTransitions = true;
            try
            {
                RefreshMinimizePillStyles(effect);
                int ms = MathHelper.Clamp(durationMs, 120, 800);
                minimizeDurationSlider.Value = ms;
                minimizeDurationReadout.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
                minimizeStatusTag.Text = FormatMinimizeStatus(effect, ms);
            }
            finally
            {
                syncingWindowTransitions = false;
            }
        });

        ShowcaseWindowFactory.RegisterMaximizeEffectSync(ctx, (effect, durationMs) =>
        {
            if (syncingWindowTransitions)
                return;

            syncingWindowTransitions = true;
            try
            {
                RefreshMaximizePillStyles(effect);
                int ms = MathHelper.Clamp(durationMs, 120, 650);
                maximizeDurationSlider.Value = ms;
                maximizeDurationReadout.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
                maximizeStatusTag.Text = FormatMaximizeStatus(effect, ms);
            }
            finally
            {
                syncingWindowTransitions = false;
            }
        });

        var body = new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(minimizeBox, maximizeBox);

        return new MacCard(
            DemoStrings.T("窗口最小化与全屏/最大化动画", "Window Minimize & Maximize Transitions"),
            DemoStrings.T(
                "一键切换全部 6 种最小化动效与 6 种全屏/最大化双帧形变动效，实时同步至当前窗口与右侧设置抽屉",
                "One-click selector for all 6 minimize effects and 6 dual-snapshot fullscreen/maximize transitions, live-synced with the window and Settings Drawer"))
        {
            Content = body
        };
    }

    private static MacElement BuildShowcaseStageSlide(
        string stepBadge,
        string title,
        string description,
        string chipA,
        string chipB,
        string presetIconName,
        MacColor gradStart,
        MacColor gradMid,
        MacColor gradEnd,
        MacColor orbColor)
    {
        var iconTile = new MacBorder(
            new MacSvgIcon(presetIconName, 30f)
            {
                UseStrokeMode = true,
                StrokeWidth = 1.9f,
                StrokeColor = MacColor.White
            })
        {
            Width = 62f,
            Height = 62f,
            Padding = new MacThickness(15f),
            CornerRadius = new MacCornerRadius(16f),
            UseSquircle = true,
            BorderThickness = 1f,
            BorderColor = MacColor.FromRgba(255, 255, 255, 0.34),
            Background = new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.16))
        };

        var iconSlot = new MacStackPanel(MacOrientation.Horizontal, 0f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(iconTile);

        var stepPill = new MacBorder(
            new MacLabel(stepBadge, MacTypographyRole.Caption1)
            {
                FontWeight = MacFontWeight.Bold,
                Color = MacColor.White
            })
        {
            Padding = new MacThickness(9f, 3f),
            CornerRadius = new MacCornerRadius(10f),
            UseSquircle = false,
            BorderThickness = 0.85f,
            BorderColor = MacColor.FromRgba(255, 255, 255, 0.36),
            Background = new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.20))
        };

        MacElement MakeGlassPill(string label) =>
            new MacBorder(
                new MacLabel(label, MacTypographyRole.Caption1)
                {
                    FontWeight = MacFontWeight.SemiBold,
                    Color = MacColor.White.WithOpacity(0.95)
                })
            {
                Padding = new MacThickness(10f, 3.5f),
                CornerRadius = new MacCornerRadius(11f),
                UseSquircle = false,
                BorderThickness = 0.85f,
                BorderColor = MacColor.FromRgba(255, 255, 255, 0.28),
                Background = new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.15))
            };

        var titleRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            stepPill,
            new MacLabel(title, MacTypographyRole.Title2)
            {
                FontWeight = MacFontWeight.Bold,
                Color = MacColor.White
            });

        var descLabel = new MacLabel(description, MacTypographyRole.Subheadline)
        {
            Color = MacColor.White.WithOpacity(0.88),
            WordWrap = true
        };

        var chipsRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f)
            .AddRange(MakeGlassPill(chipA), MakeGlassPill(chipB));

        var textCol = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(titleRow, descLabel, chipsRow);

        var grid = new MacGrid { ColumnSpacing = 18f };
        grid.Columns.Add(MacGridLength.Auto);
        grid.Columns.Add(MacGridLength.Star(1f));
        grid.Rows.Add(MacGridLength.Auto);
        grid.Add(iconSlot, 0, 0);
        grid.Add(textCol, 0, 1);

        return new TransitionShowcaseSlideCard(grid, gradStart, gradMid, gradEnd, orbColor)
        {
            Padding = new MacThickness(24f, 18f)
        };
    }

    private sealed class TransitionShowcaseSlideCard : MacElement
    {
        private readonly MacColor _gradStart;
        private readonly MacColor _gradMid;
        private readonly MacColor _gradEnd;
        private readonly MacColor _orbColor;

        public TransitionShowcaseSlideCard(
            MacElement content,
            MacColor gradStart,
            MacColor gradMid,
            MacColor gradEnd,
            MacColor orbColor)
        {
            _gradStart = gradStart;
            _gradMid = gradMid;
            _gradEnd = gradEnd;
            _orbColor = orbColor;
            AddChild(content);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            if (Children.Count == 0)
                return;

            MacRect inner = bounds.Deflate(Padding);
            MacElement child = Children[0];
            float childH = child.DesiredSize.Height > 0f
                ? Math.Min(inner.Height, child.DesiredSize.Height)
                : inner.Height;
            float y = inner.Y + Math.Max(0f, (inner.Height - childH) * 0.5f);
            child.Arrange(new MacRect(inner.X, y, inner.Width, childH));
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            var corner = new MacCornerRadius(12f);
            canvas.Save();
            try
            {
                canvas.ClipRoundRect(Bounds, corner, squircle: true);

                var bgBrush = new MacLinearGradientBrush(
                    new MacPoint(0f, 0f),
                    new MacPoint(1f, 1f),
                    new[]
                    {
                        new MacGradientStop(0f, ApplyElementOpacity(_gradStart)),
                        new MacGradientStop(0.55f, ApplyElementOpacity(_gradMid)),
                        new MacGradientStop(1f, ApplyElementOpacity(_gradEnd))
                    });
                canvas.DrawRect(Bounds, bgBrush);

                float w = Bounds.Width;
                float h = Bounds.Height;

                // Soft luminous macOS mesh highlights
                canvas.DrawEllipse(
                    new MacRect(Bounds.X + w * 0.62f, Bounds.Y - h * 0.35f, w * 0.46f, h * 1.25f),
                    new MacSolidBrush(ApplyElementOpacity(_orbColor.WithOpacity(0.26))));
                canvas.DrawEllipse(
                    new MacRect(Bounds.X - w * 0.12f, Bounds.Y + h * 0.42f, w * 0.38f, h * 0.95f),
                    new MacSolidBrush(ApplyElementOpacity(MacColor.White.WithOpacity(0.11))));
            }
            finally
            {
                canvas.Restore();
            }

            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.28)),
                strokeWidth: 1f,
                squircle: true);
        }
    }

    // =========================================================================
    // Custom Visual 9: Compact Monitor Glyph Badge for MacScreen List Rows
    // =========================================================================
    private sealed class GlyphBadgeBox : MacElement
    {
        private readonly MacIconGlyph _glyph;
        private readonly bool _highlight;

        public GlyphBadgeBox(MacIconGlyph glyph, bool highlight)
        {
            _glyph = glyph;
            _highlight = highlight;
            Width = 34f;
            Height = 34f;
            IsHitTestVisible = false;
        }

        protected override MacSize MeasureOverride(MacSize availableSize) => new(34f, 34f);

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacColor fill = _highlight
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.05));
            MacColor fg = _highlight
                ? (theme.IsDark ? theme.AccentLight : theme.AccentColor)
                : theme.SecondaryLabelColor;

            canvas.DrawRoundRect(
                Bounds,
                new MacCornerRadius(8f),
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: null,
                strokeWidth: 0f,
                squircle: true);

            const float iconSize = 17f;
            var iconRect = new MacRect(
                Bounds.X + (Bounds.Width - iconSize) * 0.5f,
                Bounds.Y + (Bounds.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);
            MacGlyphPaths.DrawGlyph(canvas, _glyph, iconRect, ApplyElementOpacity(fg), 1.65f);
        }
    }

    // =========================================================================
    // Custom Visual 10: MacCard Synchronizing Live AttachedWindow Before Measure
    // =========================================================================
    private sealed class AttachedWindowAwareCard : MacCard
    {
        private readonly Action _syncBeforeMeasure;

        public AttachedWindowAwareCard(string title, string subtitle, Action syncBeforeMeasure)
            : base(title, subtitle)
        {
            _syncBeforeMeasure = syncBeforeMeasure;
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            _syncBeforeMeasure();
            return base.MeasureOverride(availableSize);
        }
    }
}
