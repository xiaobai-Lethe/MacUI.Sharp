using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 7: Feedback, Avatars, Indicators &amp; Overlays featuring <see cref="MacBadge"/>,
/// <see cref="MacAvatar"/> + <see cref="MacAvatarGroup"/>, <see cref="MacTag"/> (all colors),
/// <see cref="MacAlertBanner"/> (all 4 severities), <see cref="MacRatingIndicator"/>,
/// <see cref="MacRelevanceIndicator"/>, <see cref="MacRangeSlider"/>, progress/capacity indicators,
/// <see cref="MacSkeleton"/>, and live triggers for <see cref="MacToastManager"/>,
/// <see cref="MacNotificationCenter"/>, <see cref="MacDrawer"/>, and <see cref="MacTourOverlay"/>.
/// </summary>
public static class FeedbackPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("反馈、头像、指示器与浮层通知", "Feedback, Avatars, Indicators & Overlays"),
            DemoStrings.T(
                "实时苹果通知中心横幅、液态玻璃悬浮轻提示、侧滑与底部抽屉、聚光灯新手导览、语义警告横幅、角标头像、星级评分、范围滑块与流光骨架屏。",
                "Live Apple Notification Center banners, Liquid Glass toast pills, sliding drawers, spotlight guided tours, semantic alert banners, badges, avatars, ratings, range sliders, and shimmer skeletons.")));

        // --- 1. Live Overlay Launchpad (Toast, NotificationCenter, Drawer, TourOverlay) ---
        var launchRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f);

        var toastInfoBtn = new MacPushButton(
            DemoStrings.T("轻提示 · 信息", "Toast · Info"),
            MacButtonVariant.Secondary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Info };
        toastInfoBtn.Clicked += () => ctx.ToastManager.Show(
            DemoStrings.T("已跨 5 个 .NET 目标框架同步工作台设计令牌。", "Synchronized workspace tokens across 5 TFMs."),
            MacAlertSeverity.Info,
            3.2);

        var toastSuccessBtn = new MacPushButton(
            DemoStrings.T("轻提示 · 成功", "Toast · Success"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Check };
        toastSuccessBtn.Clicked += () => ctx.ToastManager.Success(
            DemoStrings.T("2x Retina 高分屏 PNG 快照已无损导出。", "2x Retina PNG exported cleanly."),
            3.2);

        var toastWarnBtn = new MacPushButton(
            DemoStrings.T("轻提示 · 警告", "Toast · Warning"),
            MacButtonVariant.Secondary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Warning };
        toastWarnBtn.Clicked += () => ctx.ToastManager.Warning(
            DemoStrings.T("检测到虚拟显卡环境，已自动启用软件渲染降级。", "Software fallback active on virtual GPU."),
            3.2);

        var toastErrBtn = new MacPushButton(
            DemoStrings.T("轻提示 · 错误", "Toast · Error"),
            MacButtonVariant.Destructive,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Close };
        toastErrBtn.Clicked += () => ctx.ToastManager.Error(
            DemoStrings.T("代码签名证书已过期，请更新开发者签名凭据。", "Code-signing certificate expired."),
            3.5);

        int notifyIndex = 0;
        var notifBtn = new MacPushButton(
            DemoStrings.T("推送通知横幅", "Push Notification"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Bell };
        notifBtn.Clicked += () =>
        {
            notifyIndex++;
            if (notifyIndex % 2 == 1)
            {
                ctx.NotificationCenter.Show(new MacNotificationItem(
                    title: DemoStrings.T("TestFlight 构建已就绪", "TestFlight Build Ready"),
                    message: DemoStrings.T(
                        "MacUI.Sharp 工作台 2.0（Build 418）已通过全部 2x Retina 视觉回归测试。",
                        "MacUI.Sharp Studio 2.0 (Build 418) passed automated Retina visual regression checks."),
                    severity: MacAlertSeverity.Success,
                    appName: "App Store Connect",
                    timestampText: DemoStrings.T("刚刚", "now"),
                    actionText: DemoStrings.T("查看详情", "Inspect"),
                    onAction: () => ctx.OpenDrawer(
                        DemoStrings.T("Build 418 诊断报告", "Build 418 Diagnostics"),
                        DemoStrings.T("全部 13 个展示页已完成 2x DPI 视觉校验", "All 13 showcase pages verified at 2x DPI")),
                    durationSeconds: 7.0)
                {
                    Icon = MacIconGlyph.Sparkles
                });
            }
            else
            {
                ctx.NotificationCenter.Show(new MacNotificationItem(
                    title: DemoStrings.T("隔空投送传输请求", "AirDrop Transfer Incoming"),
                    message: DemoStrings.T(
                        "Craig 的 Mac Studio 想要与你共享 “TahoeGlassTokens.json”（14 KB）。",
                        "Craig's Mac Studio wants to share \"TahoeGlassTokens.json\" (14 KB)."),
                    severity: MacAlertSeverity.Info,
                    appName: DemoStrings.T("隔空投送", "AirDrop"),
                    timestampText: DemoStrings.T("1 分钟前", "1m ago"),
                    actionText: DemoStrings.T("接受", "Accept"),
                    onAction: () => ctx.ToastManager.Success(
                        DemoStrings.T("已通过隔空投送接收 TahoeGlassTokens.json！", "Accepted TahoeGlassTokens.json via AirDrop!")),
                    durationSeconds: 7.0)
                {
                    Icon = MacIconGlyph.Layers
                });
            }
        };

        var rightDrawerBtn = new MacPushButton(
            DemoStrings.T("呼出右侧抽屉", "Slide Right Drawer"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Sliders };
        rightDrawerBtn.Clicked += () => ctx.OpenDrawer(
            DemoStrings.T("工作台外观检查器", "Studio Appearance Inspector"),
            DemoStrings.T("侧滑毛玻璃液态视觉抽屉面板", "Sliding frosted Liquid Glass drawer panel"),
            MacDrawerPlacement.Right);

        var bottomDrawerBtn = new MacPushButton(
            DemoStrings.T("呼出底部抽屉", "Slide Bottom Drawer"),
            MacButtonVariant.Secondary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Layers };
        bottomDrawerBtn.Clicked += () => ctx.OpenDrawer(
            DemoStrings.T("活动与 GPU 遥测面板", "Activity & GPU Telemetry"),
            DemoStrings.T("底部滑出的实时渲染诊断抽屉", "Bottom-docked slide-up diagnostics drawer"),
            MacDrawerPlacement.Bottom);

        var tourBtn = new MacPushButton(
            DemoStrings.T("启动聚光灯导览", "Start Guided Tour"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Sparkles };

        launchRow.AddRange(toastInfoBtn, toastSuccessBtn, toastWarnBtn, toastErrBtn, notifBtn, rightDrawerBtn, bottomDrawerBtn, tourBtn);

        var overlayCard = new MacCard(
            DemoStrings.T("实时浮层启动台", "Live Overlay Launchpad"),
            DemoStrings.T(
                "点击任意按钮即可呈现悬浮液态玻璃轻提示、右上角通知中心卡片、侧滑抽屉或聚光灯分步导览",
                "Click any button to present live floating Toasts, Notification Center cards, sliding Drawers, or a Spotlight Tour"))
        {
            Content = launchRow
        };
        page.Add(overlayCard);

        // --- 2. Semantic Alert Banners (Info / Success / Warning / Error) ---
        var alertStack = new MacStackPanel(MacOrientation.Vertical, 8f);

        var infoBanner = new MacAlertBanner(
            title: DemoStrings.T("macOS 26 Tahoe 液态玻璃材质已就绪", "macOS 26 Tahoe Vibrancy Available"),
            message: DemoStrings.T(
                "已开启 Skia 28px–42px 背景高斯模糊与顶部高光折射描边效果。",
                "Skia backdrop Gaussian blur (28px–42px) and top specular rim highlights are active."),
            severity: MacAlertSeverity.Info,
            isClosable: true,
            actionText: DemoStrings.T("玻璃实验室", "Open Glass Lab"));
        infoBanner.ActionClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageGlass);

        var successBanner = new MacAlertBanner(
            title: DemoStrings.T("多目标框架编译验证通过", "Multi-Target Verification Passed"),
            message: DemoStrings.T(
                "net48、net8.0、net9.0、net10.0 与 net11.0 全部达成零警告零错误编译。",
                "Zero compiler errors or warnings across net48, net8.0, net9.0, net10.0, and net11.0."),
            severity: MacAlertSeverity.Success,
            isClosable: true);

        var warningBanner = new MacAlertBanner(
            title: DemoStrings.T("已检测到广色域高动态画布", "High Dynamic Range Canvas Detected"),
            message: DemoStrings.T(
                "颜色井会自动将 sRGB 十六进制色值转换为感知均匀的 OKLCH 坐标。",
                "Color wells automatically convert sRGB hex inputs into perceptual OKLCH coordinates."),
            severity: MacAlertSeverity.Warning,
            isClosable: true,
            actionText: DemoStrings.T("色彩工作室", "Color Studio"));
        warningBanner.ActionClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PagePickers);

        var errorBanner = new MacAlertBanner(
            title: DemoStrings.T("缺少沙盒文件读写权限", "Sandbox Entitlement Missing"),
            message: DemoStrings.T(
                "向工作区外部导出文件前，请先启用 com.apple.security.files.user-selected.read-write 权限。",
                "Enable com.apple.security.files.user-selected.read-write before exporting outside workspace."),
            severity: MacAlertSeverity.Error,
            isClosable: true,
            actionText: DemoStrings.T("查看清单", "Review"));
        errorBanner.ActionClicked += () => ctx.ToastManager.Show(
            DemoStrings.T("已打开应用沙盒权限检查清单。", "Opened entitlements checklist."),
            MacAlertSeverity.Info,
            2.2);

        alertStack.AddRange(infoBanner, successBanner, warningBanner, errorBanner);
        var alertsCard = new MacCard(
            DemoStrings.T("MacAlertBanner · 四种语义警告横幅", "MacAlertBanner · All 4 Semantic Severities"),
            DemoStrings.T(
                "苹果系统语义着色横幅，内置图标徽章、内联操作按钮与关闭交互",
                "Tinted Apple banners with crisp icon emblems, inline actions & close buttons"))
        {
            Content = alertStack
        };
        page.Add(alertsCard);

        // --- 3. Badges, Avatars & Avatar Group | All 8 Tag Colors ---
        var identityStack = new MacStackPanel(MacOrientation.Vertical, 14f);

        var badgeRow = new MacWrapPanel(MacOrientation.Horizontal, 14f, 8f);
        var bellWithBadge = new MacBadge(5, MacBadgeVariant.Danger)
        {
            Content = new MacIconButton(MacIconGlyph.Bell, ControlSize.Regular, isCircular: true, showBackground: true)
        };
        var msgWithOverflow = new MacBadge(128, MacBadgeVariant.Accent)
        {
            OverflowCount = 99,
            Content = new MacIconButton(MacIconGlyph.Sparkles, ControlSize.Regular, isCircular: true, showBackground: true)
        };
        var dotBadge = new MacBadge(string.Empty, MacBadgeVariant.Dot)
        {
            Content = new MacAvatar("Tim Cook", 34f, MacAvatarStatus.None) { BackgroundColor = MacColor.FromHex("#007AFF") }
        };

        badgeRow.AddRange(
            bellWithBadge,
            msgWithOverflow,
            dotBadge,
            new MacBadge(DemoStrings.T("全新", "NEW"), MacBadgeVariant.Accent),
            new MacBadge(DemoStrings.T("实时", "LIVE"), MacBadgeVariant.Success),
            new MacBadge(DemoStrings.T("测试版", "BETA"), MacBadgeVariant.Warning),
            new MacBadge(DemoStrings.T("紧急", "CRITICAL"), MacBadgeVariant.Danger),
            new MacBadge("v2.0", MacBadgeVariant.Neutral));

        var avatarRow = new MacWrapPanel(MacOrientation.Horizontal, 12f, 8f);
        var avOnline = new MacAvatar("Craig Federighi", 38f, MacAvatarStatus.Online) { BackgroundColor = MacColor.FromHex("#007AFF") };
        var avBusy = new MacAvatar("Alan Dye", 38f, MacAvatarStatus.Busy) { BackgroundColor = MacColor.FromHex("#AF52DE") };
        var avAway = new MacAvatar("Molly Anderson", 38f, MacAvatarStatus.Away) { BackgroundColor = MacColor.FromHex("#FF9500") };
        var avOffline = new MacAvatar("John Ternus", 38f, MacAvatarStatus.Offline) { BackgroundColor = MacColor.FromHex("#5856D6") };
        var avSquircle = new MacAvatar("Studio Pro", 38f, MacAvatarStatus.Online)
        {
            IsCircular = false,
            ImageSource = MacImageSource.CreateGradientBitmap(48, 48, MacColor.FromHex("#38BDF8"), MacColor.FromHex("#6366F1"))
        };
        avatarRow.AddRange(avOnline, avBusy, avAway, avOffline, avSquircle);

        var avatarGroup = new MacAvatarGroup(
            new MacAvatar("Craig Federighi", 34f) { BackgroundColor = MacColor.FromHex("#007AFF") },
            new MacAvatar("Alan Dye", 34f) { BackgroundColor = MacColor.FromHex("#AF52DE") },
            new MacAvatar("Molly Anderson", 34f) { BackgroundColor = MacColor.FromHex("#FF2D55") },
            new MacAvatar("John Ternus", 34f) { BackgroundColor = MacColor.FromHex("#34C759") },
            new MacAvatar("Greg Joswiak", 34f) { BackgroundColor = MacColor.FromHex("#FF9500") },
            new MacAvatar("Deirdre O'Brien", 34f) { BackgroundColor = MacColor.FromHex("#5AC8FA") },
            new MacAvatar("Johny Srouji", 34f) { BackgroundColor = MacColor.FromHex("#5856D6") })
        {
            MaxVisible = 4,
            AvatarSize = 34f,
            Overlap = 10f
        };

        var groupRow = new MacWrapPanel(MacOrientation.Horizontal, 12f, 6f)
            .AddRange(
                avatarGroup,
                new MacLabel(
                    DemoStrings.T("设计与工程核心团队（另含 +3 位成员）", "Design & Engineering Team (+3 overflow)"),
                    MacTypographyRole.Caption1)
                { IsSecondary = true, WordWrap = true });

        identityStack.AddRange(badgeRow, new MacDivider(), avatarRow, groupRow);

        // Tags Card (All 8 MacTagColor variants)
        var tagsStack = new MacStackPanel(MacOrientation.Vertical, 12f);
        var tagsWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);
        var tagFeedback = new MacLabel(
            DemoStrings.T(
                "点击任意标签胶囊可切换选中状态，点击关闭图标可移除标签。",
                "Click any tag pill to toggle selection or close closable tags."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void AddColorTag(string label, MacTagColor color, bool closable = false, MacIconGlyph icon = MacIconGlyph.None, bool selected = false)
        {
            var tag = new MacTag(label, color, closable, icon) { IsSelected = selected };
            tag.Clicked += () =>
            {
                tag.IsSelected = !tag.IsSelected;
                tagFeedback.Text = DemoStrings.F(
                    "标签 “{0}”（{1}）→ {2}",
                    "Tag \"{0}\" ({1}) -> {2}",
                    label,
                    color,
                    tag.IsSelected ? DemoStrings.T("已选中", "Selected") : DemoStrings.T("未选中", "Unselected"));
            };
            tag.Closed += () =>
            {
                tag.IsVisible = false;
                tagFeedback.Text = DemoStrings.F("已移除标签 “{0}”。", "Dismissed tag \"{0}\".", label);
            };
            tagsWrap.Add(tag);
        }

        AddColorTag(DemoStrings.T("中性灰", "Neutral"), MacTagColor.Neutral, icon: MacIconGlyph.Info);
        AddColorTag(DemoStrings.T("系统强调色", "Accent"), MacTagColor.Accent, icon: MacIconGlyph.Sparkles, selected: true);
        AddColorTag(DemoStrings.T("蓝 · Sequoia", "Blue · Sequoia"), MacTagColor.Blue, closable: true, icon: MacIconGlyph.Layers);
        AddColorTag(DemoStrings.T("绿 · 已验证", "Green · Verified"), MacTagColor.Green, closable: true, icon: MacIconGlyph.Check);
        AddColorTag(DemoStrings.T("橙 · 测试版", "Orange · Beta"), MacTagColor.Orange, closable: true, icon: MacIconGlyph.Warning);
        AddColorTag(DemoStrings.T("红 · 严重", "Red · Critical"), MacTagColor.Red, closable: true);
        AddColorTag(DemoStrings.T("紫 · Tahoe", "Purple · Tahoe"), MacTagColor.Purple, icon: MacIconGlyph.Palette);
        AddColorTag(DemoStrings.T("粉 · 主题演讲", "Pink · Keynote"), MacTagColor.Pink, closable: true);

        tagsStack.AddRange(tagsWrap, tagFeedback);

        var identityCard = new MacCard(
            DemoStrings.T("MacBadge、MacAvatar 与头像组", "MacBadge, MacAvatar & MacAvatarGroup"),
            DemoStrings.T("未读计数红点、在线状态环、超椭圆图像头像与叠层头像组", "Notification counts, status rings, squircle images & overlapping stacks"))
        {
            Content = identityStack
        };
        page.Add(DemoChrome.CreateTwoColumnGrid(
            identityCard,
            new MacCard(
                DemoStrings.T("MacTag · 全部 8 种苹果语义色", "MacTag · All 8 Apple Semantic Colors"),
                DemoStrings.T("访达风格语义标签胶囊，支持图标、选中高亮与关闭按钮", "Tinted Finder-style pills with icons, selection & close affordances"))
            { Content = tagsStack }));

        // --- 4. Ratings, Relevance, Range Slider | Progress, Capacity & Shimmer Skeletons ---
        var indicatorsLeft = new MacStackPanel(MacOrientation.Vertical, 12f);

        var ratingReadout = new MacLabel(
            DemoStrings.T("App Store 评分：4.5 / 5.0", "App Store Rating: 4.5 / 5.0"),
            MacTypographyRole.Headline);
        var rating = new MacRatingIndicator(value: 4.5d, maxRating: 5, allowHalfStars: true) { StarSize = 22f };
        rating.ValueChanged += v =>
            ratingReadout.Text = DemoStrings.F("App Store 评分：{0:0.0} / 5.0", "App Store Rating: {0:0.0} / 5.0", v);

        var relRow1 = new MacStackPanel(MacOrientation.Horizontal, 10f) { VerticalChildAlignment = MacVerticalAlignment.Center }
            .AddRange(
                new MacLabel(DemoStrings.T("聚光灯匹配度", "Spotlight Match"), MacTypographyRole.Caption1) { IsSecondary = true, Width = 116f },
                new MacRelevanceIndicator(0.92d, 16));
        var relRow2 = new MacStackPanel(MacOrientation.Horizontal, 10f) { VerticalChildAlignment = MacVerticalAlignment.Center }
            .AddRange(
                new MacLabel(DemoStrings.T("语义相关得分", "Semantic Score"), MacTypographyRole.Caption1) { IsSecondary = true, Width = 116f },
                new MacRelevanceIndicator(0.64d, 16));
        var relRow3 = new MacStackPanel(MacOrientation.Horizontal, 10f) { VerticalChildAlignment = MacVerticalAlignment.Center }
            .AddRange(
                new MacLabel(DemoStrings.T("候选降级命中", "Fallback Hit"), MacTypographyRole.Caption1) { IsSecondary = true, Width = 116f },
                new MacRelevanceIndicator(0.28d, 16));

        var rangeReadout = new MacLabel(
            DemoStrings.T("价格筛选区间：¥240 – ¥780", "Price Filter Range: $240 – $780"),
            MacTypographyRole.Headline);
        var rangeSlider = new MacRangeSlider(0d, 1000d, 240d, 780d) { MinimumSeparation = 50d };
        rangeSlider.RangeChanged += (lo, hi) =>
            rangeReadout.Text = DemoStrings.F(
                "价格筛选区间：¥{0} – ¥{1}",
                "Price Filter Range: ${0} – ${1}",
                (int)Math.Round(lo),
                (int)Math.Round(hi));

        var statusMiniRow = new MacWrapPanel(MacOrientation.Horizontal, 14f, 6f).AddRange(
            new MacBatteryIndicator(88d, isCharging: true, showPercentage: true),
            new MacBatteryIndicator(18d, isCharging: false, showPercentage: true) { IsLowPowerMode = true },
            new MacSignalIndicator(4, 4, MacSignalStyle.WifiArcs),
            new MacSignalIndicator(3, 4, MacSignalStyle.Bars));

        indicatorsLeft.AddRange(ratingReadout, rating, new MacDivider(), relRow1, relRow2, relRow3, new MacDivider(), rangeReadout, rangeSlider, statusMiniRow);

        var indicatorsRight = new MacStackPanel(MacOrientation.Vertical, 11f);
        var detBar = new MacProgressBar(74d, 100d);
        var indetBar = new MacProgressBar { IsIndeterminate = true };
        var capSegmented = new MacCapacityIndicator(74d, 100d, isSegmented: true) { SegmentCount = 16 };

        var ringsRow = new MacWrapPanel(MacOrientation.Horizontal, 16f, 8f)
            .AddRange(
                new MacProgressRing(16f),
                new MacProgressRing(22f),
                new MacProgressRing(28f) { Color = MacColor.FromHex("#007AFF") },
                new MacLabel(
                    DemoStrings.T("12 辐条苹果放射状加载指示器", "12-spoke Apple radial spinners"),
                    MacTypographyRole.Caption1)
                { IsSecondary = true, WordWrap = true });

        var skeletonHeaderRow = new MacGrid { ColumnSpacing = 12f };
        skeletonHeaderRow.Columns.Add(MacGridLength.Auto);
        skeletonHeaderRow.Columns.Add(MacGridLength.Star(1f));
        skeletonHeaderRow.Rows.Add(MacGridLength.Auto);
        skeletonHeaderRow.Add(new MacSkeleton(MacSkeletonShape.Circle) { Width = 42f, Height = 42f }, 0, 0);
        skeletonHeaderRow.Add(new MacSkeleton(MacSkeletonShape.TextLines, lineCount: 3), 0, 1);

        var skeletonBanner = new MacSkeleton(MacSkeletonShape.RoundedRect) { Height = 44f, CornerRadius = 10f };

        indicatorsRight.AddRange(
            new MacLabel(DemoStrings.T("确定态与不定态进度条", "Determinate & Indeterminate Progress"), MacTypographyRole.Caption1) { IsSecondary = true },
            detBar,
            indetBar,
            new MacLabel(DemoStrings.T("分段式容量指示条", "Segmented Capacity Indicator"), MacTypographyRole.Caption1) { IsSecondary = true },
            capSegmented,
            ringsRow,
            new MacDivider(MacOrientation.Horizontal, DemoStrings.T("流光骨架屏占位", "SKELETON SHIMMER")),
            skeletonHeaderRow,
            skeletonBanner);

        var indicatorsCard = new MacCard(
            DemoStrings.T("评分、相关性与范围滑块", "Ratings, Relevance & Range Slider"),
            DemoStrings.T("半星 MacRatingIndicator、16 格相关性条与双滑块 MacRangeSlider", "Half-star MacRatingIndicator, 16-bar MacRelevanceIndicator & dual-thumb MacRangeSlider"))
        {
            Content = indicatorsLeft
        };

        page.Add(DemoChrome.CreateTwoColumnGrid(
            indicatorsCard,
            new MacCard(
                DemoStrings.T("进度条、容量条与骨架屏", "Progress, Capacity & MacSkeleton"),
                DemoStrings.T("顺滑扫光动画、12 辐条进度环与流光加载占位骨架", "Animated sweeps, 12-spoke rings & shimmer loading placeholders"))
            { Content = indicatorsRight }));

        // Wire the live 3-step Spotlight Guided Tour highlighting real cards on this page!
        tourBtn.Clicked += () =>
        {
            ctx.TourOverlay.SkipButton.Text = DemoStrings.T("跳过", "Skip");
            ctx.TourOverlay.BackButton.Text = DemoStrings.T("上一步", "Back");

            var steps = new List<MacTourStep>
            {
                new(
                    DemoStrings.T("实时浮层启动台", "Live Overlay Launchpad"),
                    DemoStrings.T(
                        "随时在此触发液态玻璃悬浮轻提示、右上角通知中心卡片、侧滑抽屉或当前聚光灯分步导览。",
                        "Trigger macOS floating Toasts, top-right Notification Center cards, sliding Drawers, or this Spotlight Walkthrough at any time."),
                    overlayCard.Bounds,
                    MacPopupPlacement.BottomCenter),
                new(
                    DemoStrings.T("语义警告横幅", "Semantic Alert Banners"),
                    DemoStrings.T(
                        "信息、成功、警告与错误四种横幅均采用苹果 HIG 校准色板，在浅色与深色模式下自适应清晰呈现。",
                        "Info, Success, Warning, and Error banners use calibrated Apple HIG hues that adapt smoothly across Light and Dark themes."),
                    alertsCard.Bounds,
                    MacPopupPlacement.BottomCenter),
                new(
                    DemoStrings.T("角标、头像与交互式指示器", "Badges, Avatars & Interactive Indicators"),
                    DemoStrings.T(
                        "零第三方 UI 依赖，自由组合未读角标、在线状态环、半星评分与双滑块范围选择器。",
                        "Combine live count badges, presence rings, half-star ratings, and dual-thumb range sliders with zero external dependencies."),
                    identityCard.Bounds,
                    MacPopupPlacement.TopCenter)
            };
            ctx.TourOverlay.Start(steps);
        };

        return page;
    }
}
