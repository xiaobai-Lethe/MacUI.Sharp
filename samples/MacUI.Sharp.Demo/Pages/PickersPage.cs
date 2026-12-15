using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Design;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 6: Date, Time &amp; Color Studio featuring inline <see cref="MacCalendar"/>,
/// <see cref="MacDatePicker"/> (Combined &amp; TextualStepper), <see cref="MacDateRangePicker"/>,
/// <see cref="MacTimePicker"/> (GraphicalClock analog Apple dial + textual stepper),
/// <see cref="MacColorWell"/>, live <see cref="MacColorPicker"/>, SwiftUI-style embedded
/// <see cref="MacColorView"/> with synchronized <see cref="MacTabView"/> OKLCH/sRGB inspector,
/// combined <see cref="MacDateTimePicker"/>, and Safari/Xcode-style <see cref="MacTabStrip"/>.
/// </summary>
public static class PickersPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("日期时间与取色", "Date, Time & Color"),
            DemoStrings.T(
                "包含月历、日期与日期时间组合选择、模拟时钟表盘、取色器、嵌入式色彩面板以及浏览器 / IDE 标签栏。",
                "Calendar, date & combined date-time pickers, analog clock dial, color pickers, embedded color view, and interactive tab strip.")));

        static string FormatFriendlyDate(DateTime dt)
        {
            if (DemoStrings.IsChinese)
            {
                string[] weekdays = { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}年{1}月{2}日 {3}",
                    dt.Year,
                    dt.Month,
                    dt.Day,
                    weekdays[(int)dt.DayOfWeek]);
            }

            return dt.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
        }

        // --- 1. Calendar & Date Pickers (2-Column) ---
        var initialDate = new DateTime(2026, 6, 15);

        var calendarBody = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.Center
        };

        var calendarReadout = new MacLabel(
            DemoStrings.F("已选日期：{0}", "Selected Date: {0}", FormatFriendlyDate(initialDate)),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var calendar = new MacCalendar
        {
            DisplayMonth = new DateTime(2026, 6, 1),
            SelectedDate = initialDate,
            EnableRangeSelection = false
        };

        var rangeModeSwitch = new MacSwitch(false, DemoStrings.T("启用范围高亮", "Enable Range Highlight"));
        rangeModeSwitch.SnapAnimation();
        rangeModeSwitch.Toggled += enabled =>
        {
            calendar.EnableRangeSelection = enabled;
            if (enabled)
            {
                calendar.RangeStart = new DateTime(2026, 6, 10);
                calendar.RangeEnd = new DateTime(2026, 6, 19);
                calendarReadout.Text = DemoStrings.T(
                    "日期范围：2026-06-10 → 2026-06-19（共 10 天）",
                    "Calendar Range: 2026-06-10 → 2026-06-19 (10 days)");
            }
            else
            {
                calendar.RangeStart = null;
                calendar.RangeEnd = null;
                calendar.SelectedDate = initialDate;
                calendarReadout.Text = DemoStrings.F("已选日期：{0}", "Selected Date: {0}", FormatFriendlyDate(initialDate));
            }
        };

        calendar.RangeChanged += (start, end) =>
        {
            if (start.HasValue && end.HasValue)
            {
                int days = Math.Abs((end.Value.Date - start.Value.Date).Days) + 1;
                DateTime lo = start.Value <= end.Value ? start.Value : end.Value;
                DateTime hi = start.Value <= end.Value ? end.Value : start.Value;
                calendarReadout.Text = DemoStrings.F(
                    "日期范围：{0:yyyy-MM-dd} → {1:yyyy-MM-dd}（共 {2} 天）",
                    "Calendar Range: {0:yyyy-MM-dd} → {1:yyyy-MM-dd} ({2} days)",
                    lo,
                    hi,
                    days);
            }
            else if (start.HasValue)
            {
                calendarReadout.Text = DemoStrings.F(
                    "范围起点：{0:yyyy-MM-dd}（请再选择一个结束日期）",
                    "Range Start: {0:yyyy-MM-dd} (pick an end date)",
                    start.Value);
            }
        };

        calendarBody.AddRange(calendar, rangeModeSwitch, calendarReadout);

        var datePickersBody = new MacStackPanel(MacOrientation.Vertical, 12f);

        var combinedDatePicker = new MacDatePicker(initialDate, MacDatePickerStyle.Combined);
        var stepperDatePicker = new MacDatePicker(new DateTime(2026, 10, 22), MacDatePickerStyle.TextualStepper);

        var dateRangePicker = new MacDateRangePicker(
            startDate: new DateTime(2026, 6, 8),
            endDate: new DateTime(2026, 6, 19));

        var dateSummary = new MacDescriptions(DemoStrings.T("日程排期预览", "Schedule Preview"), columns: 1, bordered: true);

        void RefreshDateSummary()
        {
            string rangeDesc = dateRangePicker.StartDate.HasValue && dateRangePicker.EndDate.HasValue
                ? DemoStrings.F(
                    "{0:yyyy-MM-dd} → {1:yyyy-MM-dd}（共 {2} 天）",
                    "{0:yyyy-MM-dd} → {1:yyyy-MM-dd} ({2} days)",
                    dateRangePicker.StartDate.Value,
                    dateRangePicker.EndDate.Value,
                    Math.Abs((dateRangePicker.EndDate.Value - dateRangePicker.StartDate.Value).Days) + 1)
                : DemoStrings.T("未选择", "Not selected");

            dateSummary.ClearItems()
                .AddItem(DemoStrings.T("选定日期", "Selected Date"), combinedDatePicker.FormattedDate)
                .AddItem(DemoStrings.T("计划区间", "Date Range"), rangeDesc)
                .AddItem(DemoStrings.T("目标日期", "Target Date"), stepperDatePicker.FormattedDate, valueColor: MacColor.FromHex("#007AFF"));
        }

        RefreshDateSummary();

        calendar.SelectedDateChanged += dt =>
        {
            if (dt.HasValue)
            {
                calendarReadout.Text = DemoStrings.F("已选日期：{0}", "Selected Date: {0}", FormatFriendlyDate(dt.Value));
                combinedDatePicker.SelectedDate = dt.Value;
                RefreshDateSummary();
            }
        };

        combinedDatePicker.SelectedDateChanged += dt =>
        {
            calendar.SelectedDate = dt;
            calendar.DisplayMonth = new DateTime(dt.Year, dt.Month, 1);
            calendarReadout.Text = DemoStrings.F("已选日期：{0}", "Selected Date: {0}", FormatFriendlyDate(dt));
            RefreshDateSummary();
        };

        stepperDatePicker.SelectedDateChanged += _ => RefreshDateSummary();
        dateRangePicker.RangeChanged += (_, _) => RefreshDateSummary();

        datePickersBody.AddRange(
            new MacLabel(
                DemoStrings.T("MacDatePicker（组合模式 · 分段输入 + 日历浮层）", "MacDatePicker (Combined · Segmented Field + Calendar Popover)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            combinedDatePicker,
            new MacLabel(
                DemoStrings.T("MacDateRangePicker（双月联动范围弹出框）", "MacDateRangePicker (Dual-Month Linked Range Popover)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            dateRangePicker,
            new MacLabel(
                DemoStrings.T("MacDatePicker（仅文本步进器模式）", "MacDatePicker (TextualStepper Only)"),
                MacTypographyRole.Caption1)
            { IsSecondary = true, WordWrap = true },
            stepperDatePicker,
            dateSummary);

        page.Add(DemoChrome.CreateWeightedTwoColumnGrid(
            new MacCard(
                DemoStrings.T("内嵌日历 · MacCalendar", "Inline MacCalendar"),
                DemoStrings.T("支持月 / 年 / 十年视图下钻、今天胶囊与范围高亮", "Month / Year / Decade drill-down with Today pill & range highlight"))
            { Content = calendarBody },
            new MacCard(
                DemoStrings.T("日期与范围选择器", "Date & Date Range Pickers"),
                DemoStrings.T("点击日历图标即可展开毛玻璃日期弹出面板", "Click calendar icons to open frosted popover sheets"))
            { Content = datePickersBody },
            0.95f,
            1.15f));

        // --- 2. Time Studio (Analog Graphical Clock + Textual Stepper) | Color Studio (ColorWell + ColorPicker) ---
        var keynoteTime = new TimeSpan(10, 9, 30);
        bool syncingTime = false;

        var timeBody = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.Center
        };

        var analogClock = new MacTimePicker(keynoteTime, MacTimePickerStyle.GraphicalClock)
        {
            ShowSeconds = true
        };

        var textualTimePicker = new MacTimePicker(keynoteTime, MacTimePickerStyle.TextualStepper)
        {
            Use24HourFormat = false,
            ShowSeconds = true
        };

        var combinedTimePicker = new MacTimePicker(keynoteTime, MacTimePickerStyle.Combined)
        {
            Use24HourFormat = true,
            ShowSeconds = false
        };

        var timeReadout = new MacLabel(
            DemoStrings.T(
                "发布会时间：上午 10:09:30（直接拖拽模拟表盘指针试试！）",
                "Keynote Time: 10:09:30 AM (Drag hands on the analog dial!)"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void SyncTime(TimeSpan next)
        {
            if (syncingTime) return;
            syncingTime = true;
            try
            {
                analogClock.SelectedTime = next;
                textualTimePicker.SelectedTime = next;
                combinedTimePicker.SelectedTime = next;
                DateTime refDt = DateTime.Today.Add(next);
                string periodZh = next.Hours < 12 ? "上午" : "下午";
                int hour12 = next.Hours % 12;
                if (hour12 == 0) hour12 = 12;
                string zhTime = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} {1:00}:{2:00}:{3:00}",
                    periodZh,
                    hour12,
                    next.Minutes,
                    next.Seconds);
                string time24 = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:00}:{1:00}:{2:00}",
                    next.Hours,
                    next.Minutes,
                    next.Seconds);
                timeReadout.Text = DemoStrings.F(
                    "已同步时间：{0}（24 小时制 {1}）",
                    "Synchronized Time: {0} ({1})",
                    DemoStrings.IsChinese ? zhTime : refDt.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture),
                    time24);
            }
            finally
            {
                syncingTime = false;
            }
        }

        analogClock.SelectedTimeChanged += SyncTime;
        textualTimePicker.SelectedTimeChanged += SyncTime;
        combinedTimePicker.SelectedTimeChanged += SyncTime;

        var timeControlsRow = new MacWrapPanel(MacOrientation.Horizontal, 14f, 8f);
        var mode24Switch = new MacSwitch(false, DemoStrings.T("24 小时制", "24-Hour Clock"));
        mode24Switch.SnapAnimation();
        mode24Switch.Toggled += is24 => textualTimePicker.Use24HourFormat = is24;

        var secondsSwitch = new MacSwitch(true, DemoStrings.T("显示秒针", "Seconds Hand"));
        secondsSwitch.SnapAnimation();
        secondsSwitch.Toggled += showSec =>
        {
            analogClock.ShowSeconds = showSec;
            textualTimePicker.ShowSeconds = showSec;
        };
        timeControlsRow.AddRange(mode24Switch, secondsSwitch);

        var timeFieldsRow = new MacWrapPanel(MacOrientation.Horizontal, 12f, 8f)
            .AddRange(textualTimePicker, combinedTimePicker);

        timeBody.AddRange(analogClock, timeFieldsRow, timeControlsRow, timeReadout);

        // Color Studio Right Card + Synchronized MacColorView Studio Card below
        var colorBody = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.Center
        };

        MacColor initialBlue = MacColor.FromHex("#007AFF");
        bool syncingColor = false;

        var primaryWell = new MacColorWell(initialBlue) { ShowHexLabel = true, ShowAlphaCheckerboard = true };
        var purpleWell = new MacColorWell(MacColor.FromHex("#AF52DE")) { ShowHexLabel = true };
        var coralWell = new MacColorWell(MacColor.FromHex("#FF2D55")) { ShowHexLabel = true };
        var mintWell = new MacColorWell(MacColor.FromHex("#34C759")) { ShowHexLabel = true };

        var liveColorPicker = new MacColorPicker(initialBlue)
        {
            ShowAlphaSlider = true,
            ShowOklchReadout = true,
            ShowApplePresets = true
        };

        // Explicit SwiftUI-style MacColorView instance synced live with MacColorWell & MacColorPicker
        MacColor[] tahoeAuroraSwatches =
        {
            MacColor.FromHex("#007AFF"),
            MacColor.FromHex("#5856D6"),
            MacColor.FromHex("#AF52DE"),
            MacColor.FromHex("#FF2D55"),
            MacColor.FromHex("#FF9500"),
            MacColor.FromHex("#34C759"),
            MacColor.FromHex("#38BDF8"),
            MacColor.FromHex("#14B8A6"),
            MacColor.FromHex("#B8007AFF")
        };

        var liveColorView = new MacColorView(initialBlue)
        {
            ShowAlphaSlider = false,
            ShowOklchReadout = true,
            ShowApplePresets = true,
            PresetSwatches = tahoeAuroraSwatches
        };

        var colorStatus = new MacLabel(
            DemoStrings.T(
                "当前色彩：#007AFF · 点击任意 MacColorWell 可呼出悬浮毛玻璃调色板。",
                "Selected: #007AFF · Click any MacColorWell for a floating picker popover."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var colorSpecTable = new MacDescriptions(
            DemoStrings.T("当前颜色数值", "Color Values"),
            columns: 2,
            bordered: true);

        void RefreshColorSpecs(MacColor c)
        {
            (double h, double s, double v) = MacColorSpaceMath.RgbToHsv(c);
            OklchColor oklch = OklchColorMath.RgbToOklch(c);
            string hexVal = c.A < 255 ? c.ToHex(includeAlpha: true) : c.ToHex(includeAlpha: false);
            string srgbVal = string.Format(CultureInfo.InvariantCulture, "R {0} · G {1} · B {2}", c.R, c.G, c.B);
            string hsvVal = string.Format(
                CultureInfo.InvariantCulture,
                "H {0:0}° · S {1:0}% · V {2:0}%",
                Math.Round(h),
                Math.Round(s * 100.0),
                Math.Round(v * 100.0));
            string oklchVal = string.Format(
                CultureInfo.InvariantCulture,
                "L {0:0.00} · C {1:0.00} · H {2:0}°",
                oklch.L,
                oklch.C,
                Math.Round(oklch.H));
            string alphaVal = string.Format(CultureInfo.InvariantCulture, "{0}%", (int)Math.Round(c.Opacity * 100.0));

            colorSpecTable.ClearItems()
                .AddItem(DemoStrings.T("色值 (Hex)", "Hex"), hexVal, valueColor: c.WithAlpha(255))
                .AddItem(DemoStrings.T("不透明度", "Opacity"), alphaVal)
                .AddItem("RGB", srgbVal)
                .AddItem("HSV", hsvVal)
                .AddItem(DemoStrings.T("OKLCH 数值", "OKLCH"), oklchVal, colSpan: 2)
                .AddItem(
                    DemoStrings.T("联动控件", "Synced Controls"),
                    "MacColorWell ↔ MacColorPicker ↔ MacColorView",
                    colSpan: 2);
        }

        RefreshColorSpecs(initialBlue);

        void ApplyColorSync(MacColor c)
        {
            if (syncingColor) return;
            syncingColor = true;
            try
            {
                primaryWell.Color = c;
                liveColorPicker.SelectedColor = c;
                liveColorView.SelectedColor = c;
                RefreshColorSpecs(c);
                colorStatus.Text = DemoStrings.F(
                    "当前色彩：{0}（不透明度 {1}%）",
                    "Selected: {0} (Alpha {1}%)",
                    c.ToHex(includeAlpha: false),
                    (int)Math.Round(c.Opacity * 100.0));
            }
            finally
            {
                syncingColor = false;
            }
        }

        primaryWell.ColorChanged += ApplyColorSync;
        liveColorPicker.ColorChanged += ApplyColorSync;
        liveColorView.ColorChanged += ApplyColorSync;
        purpleWell.ColorChanged += ApplyColorSync;
        coralWell.ColorChanged += ApplyColorSync;
        mintWell.ColorChanged += ApplyColorSync;

        var wellsRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(primaryWell, purpleWell, coralWell, mintWell);

        colorBody.AddRange(wellsRow, liveColorPicker, colorStatus);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacTimePicker · 模拟时钟表盘", "MacTimePicker · Graphical Analog Clock"),
                DemoStrings.T("可交互拖拽指针的苹果时钟表盘，并与文本步进器实时同步", "Interactive Apple clock dial synchronized with textual stepper"))
            { Content = timeBody },
            new MacCard(
                DemoStrings.T("MacColorWell 与 MacColorPicker", "MacColorWell & MacColorPicker"),
                DemoStrings.T("二维 HSB 色谱、彩虹色相、透明通道、OKLCH 读数与系统色板", "2D HSB spectrum, rainbow Hue, Alpha, OKLCH readout & Apple presets"))
            { Content = colorBody }));

        // --- 3. Dedicated Interactive MacColorView + Synchronized OKLCH / Preset Inspector ---
        var colorViewLeft = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            HorizontalChildAlignment = MacHorizontalAlignment.Center
        };
        colorViewLeft.AddRange(
            liveColorView,
            new MacLabel(
                DemoStrings.T(
                    "MacColorView（SwiftUI ColorView 别名）与上方 MacColorWell 及主调色板实时双向同步。",
                    "MacColorView (SwiftUI ColorView alias) stays live-synced with MacColorWell & MacColorPicker above."),
                MacTypographyRole.Caption1)
            {
                IsSecondary = true,
                WordWrap = true
            });

        var presetButtonsWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);
        (string Label, string Hex, MacTagColor TagColor)[] quickPresets =
        {
            (DemoStrings.T("苹果蓝 · #007AFF", "Apple Blue · #007AFF"), "#007AFF", MacTagColor.Blue),
            (DemoStrings.T("极光靛 · #5856D6", "Aurora Indigo · #5856D6"), "#5856D6", MacTagColor.Accent),
            (DemoStrings.T("液态紫 · #AF52DE", "Tahoe Purple · #AF52DE"), "#AF52DE", MacTagColor.Purple),
            (DemoStrings.T("珊瑚粉 · #FF2D55", "Coral Rose · #FF2D55"), "#FF2D55", MacTagColor.Pink),
            (DemoStrings.T("活力橙 · #FF9500", "Sunset Orange · #FF9500"), "#FF9500", MacTagColor.Orange),
            (DemoStrings.T("翡翠绿 · #34C759", "Emerald Mint · #34C759"), "#34C759", MacTagColor.Green),
            (DemoStrings.T("冰川青 · #38BDF8", "Glacier Cyan · #38BDF8"), "#38BDF8", MacTagColor.Blue),
            (DemoStrings.T("半透雾蓝 · 72%", "Frosted Glass · 72%"), "#B8007AFF", MacTagColor.Neutral)
        };

        for (int i = 0; i < quickPresets.Length; i++)
        {
            (string label, string hex, MacTagColor tagColor) = quickPresets[i];
            MacColor presetCol = MacColor.FromHex(hex);
            var presetTag = new MacTag(label, tagColor, isClosable: false, icon: MacIconGlyph.Palette);
            presetTag.Clicked += () =>
            {
                ApplyColorSync(presetCol);
                ctx.ToastManager.Show(
                    DemoStrings.F("已通过 MacColorView 预设应用色彩：{0}", "Applied MacColorView preset: {0}", label),
                    MacAlertSeverity.Info,
                    2.0);
            };
            presetButtonsWrap.Add(presetTag);
        }

        var presetsTabBody = new MacStackPanel(MacOrientation.Vertical, 10f)
            .AddRange(
                new MacLabel(
                    DemoStrings.T(
                        "点击任意 macOS 26 Tahoe 极光预设，将同时驱动 MacColorView、MacColorPicker 与主颜色井更新：",
                        "Click any macOS 26 Tahoe Aurora preset to update MacColorView, MacColorPicker, and the primary MacColorWell together:"),
                    MacTypographyRole.Caption1)
                { IsSecondary = true, WordWrap = true },
                presetButtonsWrap);

        var inspectorTabs = new MacTabView
        {
            CenterHeader = false,
            HeaderSpacing = 12f
        };
        inspectorTabs
            .AddTab("telemetry", DemoStrings.T("颜色数值", "Color Values"), colorSpecTable)
            .AddTab("presets", DemoStrings.T("推荐配色", "Presets"), presetsTabBody);
        inspectorTabs.Header.SnapAnimation();

        var colorViewStudioGrid = DemoChrome.CreateWeightedTwoColumnGrid(
            colorViewLeft,
            inspectorTabs,
            0.90f,
            1.25f);

        page.Add(new MacCard(
            DemoStrings.T("嵌入式色彩面板（MacColorView）", "Embedded Color View (MacColorView)"),
            DemoStrings.T("紧凑的嵌入式取色面板，可实时查看色值并一键切换推荐配色", "Compact embedded color picker with live color values & quick presets"))
        {
            Content = colorViewStudioGrid
        });

        // --- 4. Combined MacDateTimePicker Showcase Card ---
        var initialReleaseDateTime = new DateTime(2026, 6, 15, 14, 30, 0);
        var dateTimePicker = new MacDateTimePicker(initialReleaseDateTime)
        {
            MinDateTime = new DateTime(2026, 1, 1, 0, 0, 0),
            MaxDateTime = new DateTime(2026, 12, 31, 23, 59, 59),
            IsClearable = true,
            Use24HourFormat = true,
            ShowSeconds = false,
            Placeholder = DemoStrings.T("选择发布日期与时间...", "Select release date & time..."),
            Tooltip = DemoStrings.T(
                "点击打开日历与时间步进组合浮层 · 点击右侧 × 一键清空 · 支持 ↑/↓ 键盘按分钟微调",
                "Click to open combined calendar & time stepper popover · Use × to clear · Press ↑/↓ to step minutes"),
            TooltipShortcut = "Space",
            Validator = dt => dt.HasValue
                ? MacValidationResult.Success
                : MacValidationResult.Warning(DemoStrings.T("尚未设定发布时间（可点「当前时间」快速填充）", "No timestamp selected (click Now to fill)"))
        };

        var dtNowBtn = new MacPushButton(
            DemoStrings.T("当前时间", "Now"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Clock,
            Tooltip = DemoStrings.T("立即填入当前系统日期与时间（自动限制在允许范围内）", "Fill with the current local date & time (clamped to allowed range)")
        };
        dtNowBtn.Clicked += () =>
        {
            dateTimePicker.SelectNow();
            ctx.ToastManager.Show(
                DemoStrings.F(
                    "已设定为当前时间：{0}",
                    "Set to current time: {0}",
                    dateTimePicker.DisplayText),
                MacAlertSeverity.Info,
                2.2);
        };

        var dtClearBtn = new MacPushButton(
            DemoStrings.T("清空", "Clear"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Close,
            Tooltip = DemoStrings.T("清空当前选中的日期与时间值", "Clear the selected date & time value")
        };
        dtClearBtn.Clicked += () => dateTimePicker.Clear();

        var dt24Switch = new MacSwitch(true, DemoStrings.T("24 小时制", "24-Hour"))
        {
            Tooltip = DemoStrings.T("切换 24 小时制或 12 小时 AM/PM 时间显示格式", "Switch between 24-hour and 12-hour AM/PM time formatting")
        };
        dt24Switch.SnapAnimation();

        var dtSecondsSwitch = new MacSwitch(false, DemoStrings.T("显示秒", "Show Seconds"))
        {
            Tooltip = DemoStrings.T("在触发框与弹出步进器中显示秒数控制", "Show seconds in both trigger field and popover stepper")
        };
        dtSecondsSwitch.SnapAnimation();

        var dtSummary = new MacDescriptions(
            DemoStrings.T("合并时间排期", "Combined Schedule"),
            columns: 1,
            bordered: true);

        void RefreshDateTimeSummary()
        {
            string formatted = string.IsNullOrEmpty(dateTimePicker.DisplayText)
                ? DemoStrings.T("已清空（等待选择）", "Cleared (not selected)")
                : dateTimePicker.DisplayText;
            string clockMode = dateTimePicker.Use24HourFormat
                ? (dateTimePicker.ShowSeconds
                    ? DemoStrings.T("24 小时制 · 含秒", "24-Hour · With Seconds")
                    : DemoStrings.T("24 小时制 · 时分", "24-Hour · Hours & Minutes"))
                : (dateTimePicker.ShowSeconds
                    ? DemoStrings.T("12 小时制 (AM/PM) · 含秒", "12-Hour (AM/PM) · With Seconds")
                    : DemoStrings.T("12 小时制 (AM/PM) · 时分", "12-Hour (AM/PM) · Hours & Minutes"));

            dtSummary.ClearItems()
                .AddItem(
                    DemoStrings.T("选定时间", "Selected"),
                    formatted,
                    valueColor: dateTimePicker.SelectedDateTime.HasValue
                        ? MacColor.FromHex("#007AFF")
                        : (MacColor?)null)
                .AddItem(DemoStrings.T("时间格式", "Clock Format"), clockMode)
                .AddItem(DemoStrings.T("可选窗口", "Allowed Window"), "2026-01-01 → 2026-12-31");
        }

        RefreshDateTimeSummary();
        dateTimePicker.SelectedDateTimeChanged += _ => RefreshDateTimeSummary();
        dt24Switch.Toggled += use24 =>
        {
            dateTimePicker.Use24HourFormat = use24;
            RefreshDateTimeSummary();
        };
        dtSecondsSwitch.Toggled += showSeconds =>
        {
            dateTimePicker.ShowSeconds = showSeconds;
            RefreshDateTimeSummary();
        };

        var dtActionsWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(dtNowBtn, dtClearBtn, dt24Switch, dtSecondsSwitch);

        var dtLeftCol = new MacStackPanel(MacOrientation.Vertical, 10f)
            .AddRange(
                new MacLabel(
                    DemoStrings.T("MacDateTimePicker（组合日历 + 时间步进 + 一键清空）", "MacDateTimePicker (Combined Calendar + Time Stepper + Clear Button)"),
                    MacTypographyRole.Caption1)
                { IsSecondary = true, WordWrap = true },
                dateTimePicker,
                dtActionsWrap);

        page.Add(new MacCard(
            DemoStrings.T("日期时间组合选择器（MacDateTimePicker）", "Combined Date & Time Picker (MacDateTimePicker)"),
            DemoStrings.T("单框整合月历与时分秒步进浮层，内置右侧清空按钮、校验提示与悬停提示", "Single-field calendar & time stepper popover with inline clear button, validation & tooltips"))
        {
            Content = DemoChrome.CreateWeightedTwoColumnGrid(dtLeftCol, dtSummary, 1.15f, 0.95f)
        });

        // --- 5. Interactive Browser / IDE MacTabStrip Showcase Card ---
        var tabStripBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        var tabStrip = new MacTabStrip
        {
            ShowAddButton = true,
            AllowTabReorder = true,
            AllowTearOff = true,
            MinTabWidth = 104f,
            MaxTabWidth = 196f,
            PinnedTabWidth = 42f,
            Tooltip = DemoStrings.T(
                "拖拽标签页可重排顺序 · 向下拖出触发分离事件 · 点击右侧 + 或按 Ctrl+T 新建标签 · Ctrl+W 关闭",
                "Drag tabs to reorder · Pull vertically to tear off · Click + or press Ctrl+T to add · Ctrl+W to close")
        };

        int nextUntitledNumber = 1;

        void PopulateDefaultTabs()
        {
            tabStrip.ClearTabs();
            nextUntitledNumber = 1;

            var homePinned = new MacTabStripItem(
                DemoStrings.T("首页", "Home"),
                MacIconGlyph.Home,
                isClosable: false,
                isPinned: true,
                tag: DemoStrings.T("固定首页标签（紧凑图标样式，始终停靠在左侧且不可关闭）", "Pinned compact icon tab anchored on the leading edge (non-closable)"))
            {
                Tooltip = DemoStrings.T("固定首页标签页（不可关闭）", "Pinned Home Tab (non-closable)")
            };

            var renderApiTab = new MacTabStripItem(
                "SkiaCanvas.cs",
                MacIconGlyph.FileCode,
                isClosable: true,
                tag: DemoStrings.T("Skia 渲染API 核心画布与液态玻璃毛玻璃合成实现", "Skia rendering API canvas & Liquid Glass backdrop compositor"))
            {
                BadgeText = "C#",
                Tooltip = DemoStrings.T("SkiaCanvas.cs · Skia 渲染API 源码", "SkiaCanvas.cs · Skia Rendering API")
            };

            var dirtyTab = new MacTabStripItem(
                "MacTabStrip.cs",
                MacIconGlyph.Layers,
                isClosable: true,
                tag: DemoStrings.T("带未保存蓝点标记（IsDirty）的可关闭标签页，可点击下方按钮切换保存状态", "Closable tab with unsaved indicator dot (IsDirty); toggle state below"))
            {
                IsDirty = true,
                Tooltip = DemoStrings.T("MacTabStrip.cs · 有未保存更改", "MacTabStrip.cs · Unsaved changes")
            };

            var tokensTab = new MacTabStripItem(
                DemoStrings.T("设计规范", "Design Tokens"),
                MacIconGlyph.Palette,
                isClosable: true,
                tag: DemoStrings.T("macOS Sequoia 与液态玻璃 OKLCH 色彩、圆角与阴影令牌预览", "macOS Sequoia & Liquid Glass OKLCH colors, squircle radii & shadow tokens"))
            {
                BadgeText = "v0.8",
                Tooltip = DemoStrings.T("设计规范 · v0.8 视觉令牌", "Design Tokens · v0.8")
            };

            tabStrip
                .AddTab(homePinned)
                .AddTab(renderApiTab)
                .AddTab(dirtyTab)
                .AddTab(tokensTab);
            tabStrip.SelectedIndex = 1;
        }

        PopulateDefaultTabs();

        var tabCountTag = new MacTag(
            DemoStrings.F("{0} 个标签页", "{0} tabs", tabStrip.Items.Count),
            MacTagColor.Blue,
            icon: MacIconGlyph.Layers)
        {
            Tooltip = DemoStrings.T("标签超出可视宽度后，右侧将自动出现 » 溢出切换菜单", "When tabs exceed strip width, an automatic » overflow menu appears")
        };

        var tabActiveSummary = new MacLabel(string.Empty, MacTypographyRole.Subheadline)
        {
            WordWrap = true
        };

        var tabStripStatus = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var toggleDirtyBtn = new MacPushButton(
            DemoStrings.T("切换未保存点", "Toggle Dirty Dot"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Edit,
            Tooltip = DemoStrings.T("为当前选中的标签页切换未保存圆点指示器", "Toggle the unsaved-changes dot indicator on the active tab")
        };

        var resetTabsBtn = new MacPushButton(
            DemoStrings.T("重置标签", "Reset Tabs"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Refresh,
            Tooltip = DemoStrings.T("恢复默认的 1 个固定标签 + 3 个可关闭工作区标签", "Restore the default pinned tab + 3 closable workspace tabs")
        };

        void RefreshTabStripInspector()
        {
            tabCountTag.Text = DemoStrings.F("{0} 个标签页", "{0} tabs", tabStrip.Items.Count);
            MacTabStripItem? active = tabStrip.SelectedItem;
            if (active == null)
            {
                tabActiveSummary.Text = DemoStrings.T("当前没有打开的标签页 — 点击 + 新建标签。", "No open tabs — click + to create a new tab.");
                toggleDirtyBtn.IsEnabled = false;
                return;
            }

            string flags = active.IsPinned
                ? DemoStrings.T("固定标签", "Pinned")
                : active.IsDirty
                    ? DemoStrings.T("未保存 · 可关闭", "Unsaved · Closable")
                    : DemoStrings.T("已保存 · 可关闭", "Saved · Closable");
            string detail = active.Tag as string ?? DemoStrings.T("交互式文档标签页", "Interactive document tab");
            tabActiveSummary.Text = DemoStrings.F(
                "当前标签：{0}（{1}）— {2}",
                "Active Tab: {0} ({1}) — {2}",
                active.Title,
                flags,
                detail);
            toggleDirtyBtn.IsEnabled = !active.IsPinned;
        }

        RefreshTabStripInspector();
        tabStripStatus.Text = DemoStrings.T(
            "试试点击右侧「+」新建标签、拖拽标签调整顺序，或点击「×」/ 中键关闭标签页。",
            "Try clicking + to add tabs, dragging tabs to reorder, or clicking × / middle-click to close.");

        tabStrip.SelectedItemChanged += _ => RefreshTabStripInspector();

        tabStrip.AddTabRequested += () =>
        {
            int num = nextUntitledNumber++;
            string newTitle = DemoStrings.F("新建标签 {0}.cs", "Untitled-{0}.cs", num);
            var added = new MacTabStripItem(
                newTitle,
                MacIconGlyph.FileText,
                isClosable: true,
                tag: DemoStrings.F("通过右侧「+」按钮新建的第 {0} 个交互标签页", "Interactive tab #{0} created from the trailing + button", num))
            {
                Tooltip = DemoStrings.F("{0} · 点击 × 或按 Ctrl+W 关闭", "{0} · Click × or press Ctrl+W to close", newTitle)
            };

            tabStrip.AddTab(added);
            tabStrip.SelectedItem = added;
            RefreshTabStripInspector();
            tabStripStatus.Text = DemoStrings.F(
                "已新建并激活标签页「{0}」（当前共 {1} 个标签）。",
                "Created and activated \"{0}\" ({1} tabs open).",
                newTitle,
                tabStrip.Items.Count);
        };

        tabStrip.TabClosed += closedItem =>
        {
            RefreshTabStripInspector();
            tabStripStatus.Text = DemoStrings.F(
                "已关闭标签页「{0}」（剩余 {1} 个标签）。",
                "Closed tab \"{0}\" ({1} remaining).",
                closedItem.Title,
                tabStrip.Items.Count);
        };

        tabStrip.TabReordered += (item, oldIdx, newIdx) =>
        {
            RefreshTabStripInspector();
            tabStripStatus.Text = DemoStrings.F(
                "已将标签「{0}」从位置 #{1} 拖拽重排至 #{2}。",
                "Reordered \"{0}\" from slot #{1} to #{2}.",
                item.Title,
                oldIdx + 1,
                newIdx + 1);
        };

        tabStrip.TabTearOffRequested += (item, _) =>
        {
            tabStripStatus.Text = DemoStrings.F(
                "检测到标签「{0}」向下拖出分离手势（可用于弹出独立窗口）。",
                "Tear-off gesture detected for \"{0}\" (ready to detach into a new window).",
                item.Title);
            ctx.ToastManager.Show(
                DemoStrings.F(
                    "标签「{0}」已触发分离手势",
                    "Tear-off requested for \"{0}\"",
                    item.Title),
                MacAlertSeverity.Info,
                2.2);
        };

        toggleDirtyBtn.Clicked += () =>
        {
            MacTabStripItem? active = tabStrip.SelectedItem;
            if (active == null || active.IsPinned)
                return;

            active.IsDirty = !active.IsDirty;
            RefreshTabStripInspector();
            tabStripStatus.Text = active.IsDirty
                ? DemoStrings.F("已为「{0}」标记未保存蓝点。", "Marked \"{0}\" as having unsaved changes.", active.Title)
                : DemoStrings.F("已清除「{0}」的未保存标记。", "Cleared unsaved indicator on \"{0}\".", active.Title);
        };

        resetTabsBtn.Clicked += () =>
        {
            PopulateDefaultTabs();
            RefreshTabStripInspector();
            tabStripStatus.Text = DemoStrings.T("已恢复默认工作区标签组。", "Restored default workspace tab strip.");
        };

        var tabStripActions = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f)
            .AddRange(toggleDirtyBtn, resetTabsBtn, tabCountTag);

        tabStripBody.AddRange(tabStrip, tabActiveSummary, tabStripActions, tabStripStatus);

        page.Add(new MacCard(
            DemoStrings.T("交互式标签栏（MacTabStrip · 浏览器 / IDE 风格）", "Interactive Tab Strip (MacTabStrip · Browser / IDE Style)"),
            DemoStrings.T("支持左侧固定图标标签、可关闭标签、未保存蓝点、拖拽重排、溢出菜单与「+」新建按钮", "Pinned icon tab, closable tabs, dirty dot, drag-reorder, overflow menu & + new-tab handler"))
        {
            Content = tabStripBody
        });

        return page;
    }
}
