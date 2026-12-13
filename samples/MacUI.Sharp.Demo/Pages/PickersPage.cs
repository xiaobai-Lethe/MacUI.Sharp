using System.Globalization;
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
/// <see cref="MacColorWell"/>, live <see cref="MacColorPicker"/>, and SwiftUI-style
/// embedded <see cref="MacColorView"/> with synchronized <see cref="MacTabView"/> OKLCH/sRGB inspector.
/// </summary>
public static class PickersPage
{
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("日期、时间与色彩工作室", "Date, Time & Color Studio"),
            DemoStrings.T(
                "原生 macOS 图形日历、分段式日期与范围弹出选择器、指针可拖拽的苹果模拟时钟表盘、颜色井以及完整 HSB / OKLCH 调色板与嵌入式 MacColorView 色彩视图。",
                "Graphical macOS calendar, segmented date & date-range popovers, analog Apple clock dial with synchronized stepper, color wells, full HSB/OKLCH color picker, and embedded MacColorView inspector.")));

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

        var dateSummary = new MacDescriptions(DemoStrings.T("版本发布排期", "Release Schedule"), columns: 1, bordered: true);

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
                .AddItem(DemoStrings.T("组合日期选择器", "Combined Picker"), combinedDatePicker.FormattedDate)
                .AddItem(DemoStrings.T("迭代冲刺周期", "Sprint Window"), rangeDesc)
                .AddItem(DemoStrings.T("正式发布里程碑", "Launch Milestone"), stepperDatePicker.FormattedDate, valueColor: MacColor.FromHex("#007AFF"));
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
            DemoStrings.T("实时色彩通道读数", "Live Color Space Telemetry"),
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
                .AddItem(DemoStrings.T("十六进制 (Hex)", "Hex Token"), hexVal, valueColor: c.WithAlpha(255))
                .AddItem(DemoStrings.T("不透明度", "Opacity"), alphaVal)
                .AddItem("sRGB", srgbVal)
                .AddItem("HSV", hsvVal)
                .AddItem(DemoStrings.T("OKLCH 感知坐标", "OKLCH Perceptual"), oklchVal, colSpan: 2)
                .AddItem(
                    DemoStrings.T("同步组件链路", "Live Sync Chain"),
                    DemoStrings.T("MacColorWell ↔ MacColorPicker ↔ MacColorView", "MacColorWell ↔ MacColorPicker ↔ MacColorView"),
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
            .AddTab("telemetry", DemoStrings.T("实时色彩通道", "Color Telemetry"), colorSpecTable)
            .AddTab("presets", DemoStrings.T("Tahoe 极光色板", "Tahoe Presets"), presetsTabBody);
        inspectorTabs.Header.SnapAnimation();

        var colorViewStudioGrid = DemoChrome.CreateWeightedTwoColumnGrid(
            colorViewLeft,
            inspectorTabs,
            0.90f,
            1.25f);

        page.Add(new MacCard(
            DemoStrings.T("MacColorView · 嵌入式色彩视图与检查器", "MacColorView · Embedded SwiftUI Color View & Inspector"),
            DemoStrings.T("紧凑型嵌入式色板视图，搭配实时 OKLCH / sRGB / HSV 通道监控与 Tahoe 极光快捷配色", "Compact embedded MacColorView paired with live OKLCH / sRGB / HSV readouts & Tahoe Aurora presets"))
        {
            Content = colorViewStudioGrid
        });

        return page;
    }
}
