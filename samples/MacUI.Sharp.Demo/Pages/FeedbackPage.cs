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
            DemoStrings.T("提示与通知", "Alerts & Notices"),
            DemoStrings.T(
                "展示悬浮轻提示、通知横幅、侧滑和底部抽屉、分步引导、提示条、头像角标、星级评分、区间滑块、进度条和骨架屏。",
                "Toast messages, notification banners, sliding drawers, guided tours, alert banners, badges, avatars, ratings, range sliders, progress bars, and loading skeletons.")));

        // --- 1. Live Overlay Launchpad (Toast, NotificationCenter, Drawer, TourOverlay) ---
        var launchRow = new MacWrapPanel(MacOrientation.Horizontal, 10f, 8f);

        var toastInfoBtn = new MacPushButton(
            DemoStrings.T("轻提示 · 信息", "Toast · Info"),
            MacButtonVariant.Secondary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Info };
        toastInfoBtn.Clicked += () => ctx.ToastManager.Show(
            DemoStrings.T("已同步当前外观和主题设置。", "Synced theme and appearance settings."),
            MacAlertSeverity.Info,
            3.2);

        var toastSuccessBtn = new MacPushButton(
            DemoStrings.T("轻提示 · 成功", "Toast · Success"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Check };
        toastSuccessBtn.Clicked += () => ctx.ToastManager.Success(
            DemoStrings.T("高清预览图已保存完成。", "High-res preview saved cleanly."),
            3.2);

        var toastWarnBtn = new MacPushButton(
            DemoStrings.T("轻提示 · 警告", "Toast · Warning"),
            MacButtonVariant.Secondary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Warning };
        toastWarnBtn.Clicked += () => ctx.ToastManager.Warning(
            DemoStrings.T("当前正使用软件兼容模式显示。", "Running in software compatibility mode."),
            3.2);

        var toastErrBtn = new MacPushButton(
            DemoStrings.T("轻提示 · 错误", "Toast · Error"),
            MacButtonVariant.Destructive,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Close };
        toastErrBtn.Clicked += () => ctx.ToastManager.Error(
            DemoStrings.T("保存失败，请检查文件权限后重试。", "Could not save — please check permissions and try again."),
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
                    title: DemoStrings.T("新版本准备就绪", "Update Ready"),
                    message: DemoStrings.T(
                        "MacUI.Sharp 示例 2.0 已完成全部 14 个页面的视觉检查。",
                        "MacUI.Sharp Demo 2.0 passed visual checks across all 14 pages."),
                    severity: MacAlertSeverity.Success,
                    appName: "MacUI.Sharp",
                    timestampText: DemoStrings.T("刚刚", "now"),
                    actionText: DemoStrings.T("查看详情", "Details"),
                    onAction: () => ctx.OpenDrawer(
                        DemoStrings.T("检查结果", "Check Summary"),
                        DemoStrings.T("14 个示例页在高清屏下均显示正常", "All 14 demo pages verified at 2x Retina")),
                    durationSeconds: 7.0)
                {
                    Icon = MacIconGlyph.Sparkles
                });
            }
            else
            {
                ctx.NotificationCenter.Show(new MacNotificationItem(
                    title: DemoStrings.T("隔空投送文件请求", "AirDrop Transfer Incoming"),
                    message: DemoStrings.T(
                        "Craig 的 Mac Studio 想要与你共享 “ThemePreset.json”（14 KB）。",
                        "Craig's Mac Studio wants to share \"ThemePreset.json\" (14 KB)."),
                    severity: MacAlertSeverity.Info,
                    appName: DemoStrings.T("隔空投送", "AirDrop"),
                    timestampText: DemoStrings.T("1 分钟前", "1m ago"),
                    actionText: DemoStrings.T("接受", "Accept"),
                    onAction: () => ctx.ToastManager.Success(
                        DemoStrings.T("已接收 ThemePreset.json！", "Accepted ThemePreset.json via AirDrop!")),
                    durationSeconds: 7.0)
                {
                    Icon = MacIconGlyph.Layers
                });
            }
        };

        var rightDrawerBtn = new MacPushButton(
            DemoStrings.T("打开右侧抽屉", "Slide Right Drawer"),
            MacButtonVariant.Glass,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Sliders };
        rightDrawerBtn.Clicked += () => ctx.OpenDrawer(
            DemoStrings.T("外观与设置", "Appearance & Settings"),
            DemoStrings.T("从右侧滑出的设置抽屉", "Slide-over settings drawer"),
            MacDrawerPlacement.Right);

        var bottomDrawerBtn = new MacPushButton(
            DemoStrings.T("打开底部抽屉", "Slide Bottom Drawer"),
            MacButtonVariant.Secondary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Layers };
        bottomDrawerBtn.Clicked += () => ctx.OpenDrawer(
            DemoStrings.T("系统状态面板", "Status Panel"),
            DemoStrings.T("从底部滑出的信息抽屉", "Bottom slide-up info drawer"),
            MacDrawerPlacement.Bottom);

        var tourBtn = new MacPushButton(
            DemoStrings.T("开始分步引导", "Start Guided Tour"),
            MacButtonVariant.Primary,
            ControlSize.Regular)
        { Icon = MacIconGlyph.Sparkles };

        launchRow.AddRange(toastInfoBtn, toastSuccessBtn, toastWarnBtn, toastErrBtn, notifBtn, rightDrawerBtn, bottomDrawerBtn, tourBtn);

        var overlayCard = new MacCard(
            DemoStrings.T("浮层与提示体验", "Interactive Overlays"),
            DemoStrings.T(
                "点击下方按钮弹出轻提示、右上角通知横幅、抽屉面板或分步功能引导",
                "Try floating toasts, top-right notifications, sliding drawers, or a guided tour"))
        {
            Content = launchRow
        };
        page.Add(overlayCard);

        // --- 2. Semantic Alert Banners (Info / Success / Warning / Error) ---
        var alertStack = new MacStackPanel(MacOrientation.Vertical, 8f);

        var infoBanner = new MacAlertBanner(
            title: DemoStrings.T("液态玻璃效果已开启", "Liquid Glass Active"),
            message: DemoStrings.T(
                "当前已启用柔和背景模糊与清透高光边框效果。",
                "Soft backdrop blur and subtle highlight borders are turned on."),
            severity: MacAlertSeverity.Info,
            isClosable: true,
            actionText: DemoStrings.T("查看效果", "Explore Glass"));
        infoBanner.ActionClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PageGlass);

        var successBanner = new MacAlertBanner(
            title: DemoStrings.T("多版本兼容性检查已通过", "All 5 .NET Versions Ready"),
            message: DemoStrings.T(
                ".NET 4.8、.NET 8、.NET 9、.NET 10 与 .NET 11 均编译通过，零错误零警告。",
                "Zero compiler errors or warnings across net48, net8.0, net9.0, net10.0, and net11.0."),
            severity: MacAlertSeverity.Success,
            isClosable: true);

        var warningBanner = new MacAlertBanner(
            title: DemoStrings.T("丰富色彩模式已启用", "Rich Color Mode Active"),
            message: DemoStrings.T(
                "取色器支持 Hex、RGB、HSV 和 OKLCH 多种色值实时查看与切换。",
                "Color pickers display live Hex, RGB, HSV, and OKLCH values."),
            severity: MacAlertSeverity.Warning,
            isClosable: true,
            actionText: DemoStrings.T("去试试取色", "Color Picker"));
        warningBanner.ActionClicked += () => ctx.NavigateToPage(ShowcaseWindowFactory.PagePickers);

        var errorBanner = new MacAlertBanner(
            title: DemoStrings.T("需要文件夹访问权限", "Folder Access Needed"),
            message: DemoStrings.T(
                "向工作目录以外的位置保存文件前，请先授予文件夹读写权限。",
                "Please grant write permission before saving files outside the workspace folder."),
            severity: MacAlertSeverity.Error,
            isClosable: true,
            actionText: DemoStrings.T("查看说明", "Review"));
        errorBanner.ActionClicked += () => ctx.ToastManager.Show(
            DemoStrings.T("已打开权限说明。", "Opened permissions guide."),
            MacAlertSeverity.Info,
            2.2);

        alertStack.AddRange(infoBanner, successBanner, warningBanner, errorBanner);
        var alertsCard = new MacCard(
            DemoStrings.T("提示横幅（MacAlertBanner）", "Alert Banners (MacAlertBanner)"),
            DemoStrings.T(
                "信息、成功、警告、错误四种提示样式，支持操作按钮和关闭",
                "Info, Success, Warning, and Error banners with optional actions & close button"))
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
            DemoStrings.T("角标、头像与头像组", "Badges, Avatars & Avatar Group"),
            DemoStrings.T("未读计数红点、在线状态环、圆角图像头像与叠层头像组", "Unread count badges, status rings, rounded avatars & overlapping stacks"))
        {
            Content = identityStack
        };
        page.Add(DemoChrome.CreateTwoColumnGrid(
            identityCard,
            new MacCard(
                DemoStrings.T("彩色标签（MacTag）· 8 种配色", "Color Tags (MacTag) · 8 Colors"),
                DemoStrings.T("访达风格彩色标签，支持图标、点击选中与关闭移除", "Finder-style color pills with icons, selection & close buttons"))
            { Content = tagsStack }));

        // --- 4. Ratings, Relevance, Range Slider | Progress, Capacity & Shimmer Skeletons ---
        var indicatorsLeft = new MacStackPanel(MacOrientation.Vertical, 12f);

        var ratingReadout = new MacLabel(
            DemoStrings.T("用户评分：4.5 / 5.0", "Rating: 4.5 / 5.0"),
            MacTypographyRole.Headline);
        var rating = new MacRatingIndicator(value: 4.5d, maxRating: 5, allowHalfStars: true) { StarSize = 22f };
        rating.ValueChanged += v =>
            ratingReadout.Text = DemoStrings.F("用户评分：{0:0.0} / 5.0", "Rating: {0:0.0} / 5.0", v);

        var relRow1 = new MacStackPanel(MacOrientation.Horizontal, 10f) { VerticalChildAlignment = MacVerticalAlignment.Center }
            .AddRange(
                new MacLabel(DemoStrings.T("关键词匹配", "Search Match"), MacTypographyRole.Caption1) { IsSecondary = true, Width = 116f },
                new MacRelevanceIndicator(0.92d, 16));
        var relRow2 = new MacStackPanel(MacOrientation.Horizontal, 10f) { VerticalChildAlignment = MacVerticalAlignment.Center }
            .AddRange(
                new MacLabel(DemoStrings.T("内容相关度", "Relevance"), MacTypographyRole.Caption1) { IsSecondary = true, Width = 116f },
                new MacRelevanceIndicator(0.64d, 16));
        var relRow3 = new MacStackPanel(MacOrientation.Horizontal, 10f) { VerticalChildAlignment = MacVerticalAlignment.Center }
            .AddRange(
                new MacLabel(DemoStrings.T("部分匹配", "Partial Match"), MacTypographyRole.Caption1) { IsSecondary = true, Width = 116f },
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
                    DemoStrings.T("浮层与提示体验", "Interactive Overlays"),
                    DemoStrings.T(
                        "随时点击按钮试试悬浮轻提示、右上角通知横幅、侧滑抽屉，或重新体验这个分步引导。",
                        "Try floating toasts, top-right notification banners, sliding drawers, or replay this walkthrough anytime."),
                    overlayCard.Bounds,
                    MacPopupPlacement.BottomCenter),
                new(
                    DemoStrings.T("提示横幅", "Alert Banners"),
                    DemoStrings.T(
                        "信息、成功、警告与错误四种提示条都会在浅色和深色模式下自动调整柔和色彩。",
                        "Info, Success, Warning, and Error banners adapt smoothly across Light and Dark modes."),
                    alertsCard.Bounds,
                    MacPopupPlacement.BottomCenter),
                new(
                    DemoStrings.T("角标、头像与常用指示器", "Badges, Avatars & Indicators"),
                    DemoStrings.T(
                        "自由组合未读角标、在线状态、星级评分和区间滑块，让状态反馈一目了然。",
                        "Combine unread count badges, online status rings, star ratings, and range sliders for clear status feedback."),
                    identityCard.Bounds,
                    MacPopupPlacement.TopCenter)
            };
            ctx.TourOverlay.Start(steps);
        };

        return page;
    }
}
