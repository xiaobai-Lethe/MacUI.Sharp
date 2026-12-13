using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Localization;

[CollectionDefinition("MacLocalizationSerial", DisableParallelization = true)]
public sealed class MacLocalizationSerialCollection
{
}

[Collection("MacLocalizationSerial")]
public sealed class CoreControlsLocalizationTests
{
    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 420f,
        float height = 300f,
        MacTheme? theme = null)
    {
        if (theme != null)
            element.LocalTheme = theme;

        element.Measure(new MacSize(width, height));
        element.Arrange(new MacRect(0f, 0f, width, height));

        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    private static MacWindowRoot HostInWindow(
        MacElement content,
        float width = 920f,
        float height = 640f,
        MacTheme? theme = null)
    {
        var root = new MacWindowRoot(theme ?? MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = content
        };
        root.Measure(new MacSize(width, height));
        root.Arrange(new MacRect(0f, 0f, width, height));
        return root;
    }

    private static RecordingCanvas RenderRootBalanced(MacWindowRoot root)
    {
        var canvas = new RecordingCanvas();
        root.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    private static void RunWithLanguageRestore(Action testBody)
    {
        string previousLanguage = MacLocalization.Current.CurrentLanguage;
        try
        {
            testBody();
        }
        finally
        {
            MacLocalization.Current.CurrentLanguage = previousLanguage;
        }
    }

    [Fact]
    public void MacLocalization_BuiltInDictionariesAndDateHelpers_SwitchBetweenEnglishAndChinese()
    {
        RunWithLanguageRestore(() =>
        {
            MacLocalization loc = MacLocalization.Current;

            loc.CurrentLanguage = MacLocalization.English;
            Assert.Equal("OK", loc.Get("common.ok"));
            Assert.Equal("Cancel", loc.Get("common.cancel"));
            Assert.Equal("Apply", loc.Get("common.apply"));
            Assert.Equal("Previous", loc.Get("common.previous"));
            Assert.Equal("Next", loc.Get("common.next"));
            Assert.Equal("Skip", loc.Get("common.skip"));
            Assert.Equal("No Data", loc.Get("common.noData"));
            Assert.Equal("No Items", loc.Get("common.noItems"));
            Assert.Equal("Step 2 of 4", loc.Format("common.stepProgress", 2, 4));
            Assert.Equal("January", loc.GetMonthName(1));
            Assert.Equal("June", loc.GetMonthName(6));
            Assert.Equal("December", loc.GetMonthName(12));
            Assert.Equal("Jan", loc.GetShortMonthName(1));
            Assert.Equal("Dec", loc.GetShortMonthName(12));
            Assert.Equal("Su", loc.GetShortWeekdayName(0));
            Assert.Equal("Sa", loc.GetShortWeekdayName(6));
            Assert.Equal("June 2026", loc.FormatMonthYear(2026, 6));
            Assert.Equal("2026", loc.FormatYear(2026));
            Assert.Equal("Date Modified", loc.Get("fileDialog.dateModified"));
            Assert.Equal("Favorites", loc.Get("fileDialog.favorites"));

            loc.CurrentLanguage = MacLocalization.ChineseSimplified;
            Assert.Equal("好", loc.Get("common.ok"));
            Assert.Equal("取消", loc.Get("common.cancel"));
            Assert.Equal("应用", loc.Get("common.apply"));
            Assert.Equal("上一步", loc.Get("common.previous"));
            Assert.Equal("下一步", loc.Get("common.next"));
            Assert.Equal("跳过", loc.Get("common.skip"));
            Assert.Equal("暂无数据", loc.Get("common.noData"));
            Assert.Equal("暂无项目", loc.Get("common.noItems"));
            Assert.Equal("第 2 / 4 步", loc.Format("common.stepProgress", 2, 4));
            Assert.Equal("1月", loc.GetMonthName(1));
            Assert.Equal("6月", loc.GetMonthName(6));
            Assert.Equal("12月", loc.GetMonthName(12));
            Assert.Equal("1月", loc.GetShortMonthName(1));
            Assert.Equal("12月", loc.GetShortMonthName(12));
            Assert.Equal("日", loc.GetShortWeekdayName(0));
            Assert.Equal("一", loc.GetShortWeekdayName(1));
            Assert.Equal("六", loc.GetShortWeekdayName(6));
            Assert.Equal("2026年6月", loc.FormatMonthYear(2026, 6));
            Assert.Equal("2026年", loc.FormatYear(2026));
            Assert.Equal("修改日期", loc.Get("fileDialog.dateModified"));
            Assert.Equal("个人收藏", loc.Get("fileDialog.favorites"));

            // Out-of-bounds helper inputs clamp/wrap safely
            Assert.Equal("1月", loc.GetMonthName(0));
            Assert.Equal("12月", loc.GetMonthName(99));
            Assert.Equal("六", loc.GetShortWeekdayName(-1));
            Assert.Equal("日", loc.GetShortWeekdayName(7));
        });
    }

    [Fact]
    public void MacCalendar_And_MacDatePicker_DynamicallyTranslateMonthWeekdaysYearViewAndToday()
    {
        RunWithLanguageRestore(() =>
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;

            var calendar = new MacCalendar
            {
                FirstDayOfWeek = DayOfWeek.Sunday,
                DisplayMonth = new DateTime(2026, 6, 1)
            };

            RecordingCanvas enMonth = LayoutAndRender(calendar, 280f, 290f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.Contains(enMonth.Records, r => r.Command == "DrawText" && r.Detail == "June 2026");
            Assert.Contains(enMonth.Records, r => r.Command == "DrawText" && r.Detail == "Today");
            Assert.Contains(enMonth.Records, r => r.Command == "DrawText" && r.Detail == "Su");
            Assert.Contains(enMonth.Records, r => r.Command == "DrawText" && r.Detail == "Sa");

            // Switch live to Simplified Chinese on the same MacCalendar instance
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;

            RecordingCanvas zhMonth = LayoutAndRender(calendar, 280f, 290f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhMonth.Records, r => r.Command == "DrawText" && r.Detail == "2026年6月");
            Assert.Contains(zhMonth.Records, r => r.Command == "DrawText" && r.Detail == "今天");
            Assert.Contains(zhMonth.Records, r => r.Command == "DrawText" && r.Detail == "日");
            Assert.Contains(zhMonth.Records, r => r.Command == "DrawText" && r.Detail == "六");

            // Year mode reflects localized year header and short month labels
            calendar.ViewMode = MacCalendarViewMode.Year;
            RecordingCanvas zhYear = LayoutAndRender(calendar, 280f, 290f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhYear.Records, r => r.Command == "DrawText" && r.Detail == "2026年");
            Assert.Contains(zhYear.Records, r => r.Command == "DrawText" && r.Detail == "1月");
            Assert.Contains(zhYear.Records, r => r.Command == "DrawText" && r.Detail == "12月");

            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            RecordingCanvas enYear = LayoutAndRender(calendar, 280f, 290f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(enYear.Records, r => r.Command == "DrawText" && r.Detail == "2026");
            Assert.Contains(enYear.Records, r => r.Command == "DrawText" && r.Detail == "Jan");
            Assert.Contains(enYear.Records, r => r.Command == "DrawText" && r.Detail == "Dec");

            // Graphical MacDatePicker inherits calendar localization seamlessly
            var datePicker = new MacDatePicker(new DateTime(2026, 6, 15), MacDatePickerStyle.Graphical);
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            RecordingCanvas zhPicker = LayoutAndRender(datePicker, 280f, 290f, MacTheme.Light(MacVisualStyle.Classic));
            Assert.Contains(zhPicker.Records, r => r.Command == "DrawText" && r.Detail == "2026年6月");
            Assert.Contains(zhPicker.Records, r => r.Command == "DrawText" && r.Detail == "今天");
        });
    }

    [Fact]
    public void MacDateRangePicker_DynamicallyTranslatesPlaceholdersFooterAndSummary_WhilePreservingCustomOverrides()
    {
        RunWithLanguageRestore(() =>
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;

            var picker = new MacDateRangePicker();
            MacWindowRoot root = HostInWindow(picker, 960f, 680f, MacTheme.Light(MacVisualStyle.LiquidGlass));

            RecordingCanvas enEmpty = RenderRootBalanced(root);
            Assert.Contains(enEmpty.Records, r => r.Command == "DrawText" && r.Detail == "Start date");
            Assert.Contains(enEmpty.Records, r => r.Command == "DrawText" && r.Detail == "End date");

            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            RecordingCanvas zhEmpty = RenderRootBalanced(root);
            Assert.Contains(zhEmpty.Records, r => r.Command == "DrawText" && r.Detail == "开始日期");
            Assert.Contains(zhEmpty.Records, r => r.Command == "DrawText" && r.Detail == "结束日期");

            // Open dual-month popup with selected range and verify Chinese + English dynamic translation
            picker.SetRange(new DateTime(2026, 6, 5), new DateTime(2026, 6, 12));
            picker.OpenDropDown();

            RecordingCanvas zhPopup = RenderRootBalanced(root);
            Assert.Contains(zhPopup.Records, r => r.Command == "DrawText" && r.Detail == "2026年6月");
            Assert.Contains(zhPopup.Records, r => r.Command == "DrawText" && r.Detail == "2026年7月");
            Assert.Contains(zhPopup.Records, r => r.Command == "DrawText" && r.Detail == "今天");
            Assert.Contains(zhPopup.Records, r => r.Command == "DrawText" && r.Detail == "清除");
            Assert.Contains(zhPopup.Records, r => r.Command == "DrawText" && r.Detail != null && r.Detail.IndexOf("8 天", StringComparison.Ordinal) >= 0);

            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            RecordingCanvas enPopup = RenderRootBalanced(root);
            Assert.Contains(enPopup.Records, r => r.Command == "DrawText" && r.Detail == "June 2026");
            Assert.Contains(enPopup.Records, r => r.Command == "DrawText" && r.Detail == "July 2026");
            Assert.Contains(enPopup.Records, r => r.Command == "DrawText" && r.Detail == "Today");
            Assert.Contains(enPopup.Records, r => r.Command == "DrawText" && r.Detail == "Clear");
            Assert.Contains(enPopup.Records, r => r.Command == "DrawText" && r.Detail != null && r.Detail.IndexOf("8 days", StringComparison.Ordinal) >= 0);

            picker.CloseDropDown();

            // Explicit custom placeholder overrides stay preserved across language switches
            picker.Clear();
            picker.PlaceholderStart = "Check-in";
            picker.PlaceholderEnd = "Check-out";
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            RecordingCanvas customCanvas = RenderRootBalanced(root);
            Assert.Contains(customCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Check-in");
            Assert.Contains(customCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Check-out");
        });
    }

    [Fact]
    public void MacTourOverlay_DynamicallyTranslatesButtonsAndStepCounter_WhilePreservingCustomOverrides()
    {
        RunWithLanguageRestore(() =>
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;

            var tour = new MacTourOverlay();
            var steps = new[]
            {
                new MacTourStep("Step One", "Intro step", new MacRect(20f, 80f, 160f, 120f), MacPopupPlacement.RightStart),
                new MacTourStep("Step Two", "Final step", new MacRect(320f, 120f, 180f, 40f), MacPopupPlacement.BottomCenter)
            };

            tour.Start(steps);
            Assert.Equal("Skip", tour.SkipButton.Text);
            Assert.Equal("Next", tour.NextButton.Text);
            RecordingCanvas enStep0 = LayoutAndRender(tour, 900f, 600f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.Contains(enStep0.Records, r => r.Command == "DrawText" && r.Detail == "1 / 2");

            tour.Next();
            Assert.Equal("Previous", tour.BackButton.Text);
            Assert.Equal("Done", tour.NextButton.Text);

            // Switch live to Chinese on final step
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            Assert.Equal("跳过", tour.SkipButton.Text);
            Assert.Equal("上一步", tour.BackButton.Text);
            Assert.Equal("完成", tour.NextButton.Text);
            RecordingCanvas zhStep1 = LayoutAndRender(tour, 900f, 600f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhStep1.Records, r => r.Command == "DrawText" && r.Detail == "第 2 / 2 步");
            Assert.Contains(zhStep1.Records, r => r.Command == "DrawText" && r.Detail == "上一步");
            Assert.Contains(zhStep1.Records, r => r.Command == "DrawText" && r.Detail == "完成");
            Assert.Contains(zhStep1.Records, r => r.Command == "DrawText" && r.Detail == "跳过");

            // Step back to index 0 -> Next button switches to "下一步"
            tour.Previous();
            Assert.Equal("下一步", tour.NextButton.Text);
            RecordingCanvas zhStep0 = LayoutAndRender(tour, 900f, 600f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhStep0.Records, r => r.Command == "DrawText" && r.Detail == "第 1 / 2 步");
            Assert.Contains(zhStep0.Records, r => r.Command == "DrawText" && r.Detail == "下一步");

            // Explicit button text override is preserved across language switches
            tour.SkipButton.Text = "Dismiss";
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            Assert.Equal("Dismiss", tour.SkipButton.Text);
            Assert.Equal("Next", tour.NextButton.Text);
        });
    }

    [Fact]
    public void MacChart_DynamicallyTranslatesEmptyStateAndDonutTotal_WhilePreservingCustomEmptyText()
    {
        RunWithLanguageRestore(() =>
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;

            var emptyChart = new MacChart("Empty Telemetry", chartType: MacChartType.Line);
            RecordingCanvas enEmpty = LayoutAndRender(emptyChart, 440f, 260f, MacTheme.Light(MacVisualStyle.Classic));
            Assert.Contains(enEmpty.Records, r => r.Command == "DrawText" && r.Detail == "No Data");

            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            RecordingCanvas zhEmpty = LayoutAndRender(emptyChart, 440f, 260f, MacTheme.Light(MacVisualStyle.Classic));
            Assert.Contains(zhEmpty.Records, r => r.Command == "DrawText" && r.Detail == "暂无数据");

            // Custom EmptyText override is preserved
            emptyChart.EmptyText = "Waiting for metrics...";
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            RecordingCanvas customEmpty = LayoutAndRender(emptyChart, 440f, 260f, MacTheme.Light(MacVisualStyle.Classic));
            Assert.Contains(customEmpty.Records, r => r.Command == "DrawText" && r.Detail == "Waiting for metrics...");

            // Donut chart center "Total" KPI caption translates dynamically
            var donut = new MacChart("Storage", chartType: MacChartType.Donut);
            donut.AddSeries("Disk", new[]
            {
                new MacChartPoint("Apps", 60),
                new MacChartPoint("Docs", 40)
            });

            RecordingCanvas enDonut = LayoutAndRender(donut, 440f, 280f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.Contains(enDonut.Records, r => r.Command == "DrawText" && r.Detail == "Total");

            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            RecordingCanvas zhDonut = LayoutAndRender(donut, 440f, 280f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhDonut.Records, r => r.Command == "DrawText" && r.Detail == "总计");
        });
    }

    [Fact]
    public void MacFileDialogView_DynamicallyTranslatesChromeColumnsButtonsAndEmptyStates()
    {
        RunWithLanguageRestore(() =>
        {
            var vfs = new VirtualFileSystemProvider(populateSampleData: false);
            vfs
                .AddDirectory("/Workspace/Docs")
                .AddFile("/Workspace/Docs/Readme.md", 1024)
                .AddFavorite("Docs", "/Workspace/Docs", MacIconGlyph.Folder);

            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            var dialog = new MacFileDialogView(vfs, MacFileDialogMode.OpenFile);

            RecordingCanvas enOpen = LayoutAndRender(dialog, 780f, 480f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.Contains(enOpen.Records, r => r.Command == "DrawText" && r.Detail == "Favorites");
            Assert.Contains(enOpen.Records, r => r.Command == "DrawText" && r.Detail == "Name");
            Assert.Contains(enOpen.Records, r => r.Command == "DrawText" && r.Detail == "Kind");
            Assert.Contains(enOpen.Records, r => r.Command == "DrawText" && r.Detail == "Size");
            Assert.Contains(enOpen.Records, r => r.Command == "DrawText" && r.Detail == "Date Modified");
            Assert.Contains(enOpen.Records, r => r.Command == "DrawText" && r.Detail == "Open");
            Assert.Contains(enOpen.Records, r => r.Command == "DrawText" && r.Detail == "Cancel");
            Assert.Contains(enOpen.Records, r => r.Command == "DrawText" && r.Detail == "Search");

            // Switch live to Simplified Chinese
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            RecordingCanvas zhOpen = LayoutAndRender(dialog, 780f, 480f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhOpen.Records, r => r.Command == "DrawText" && r.Detail == "个人收藏");
            Assert.Contains(zhOpen.Records, r => r.Command == "DrawText" && r.Detail == "名称");
            Assert.Contains(zhOpen.Records, r => r.Command == "DrawText" && r.Detail == "种类");
            Assert.Contains(zhOpen.Records, r => r.Command == "DrawText" && r.Detail == "大小");
            Assert.Contains(zhOpen.Records, r => r.Command == "DrawText" && r.Detail == "修改日期");
            Assert.Contains(zhOpen.Records, r => r.Command == "DrawText" && r.Detail == "打开");
            Assert.Contains(zhOpen.Records, r => r.Command == "DrawText" && r.Detail == "取消");
            Assert.Contains(zhOpen.Records, r => r.Command == "DrawText" && r.Detail == "搜索");

            // SaveFile mode in Chinese
            dialog.Mode = MacFileDialogMode.SaveFile;
            RecordingCanvas zhSave = LayoutAndRender(dialog, 780f, 500f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhSave.Records, r => r.Command == "DrawText" && r.Detail == "保存");
            Assert.Contains(zhSave.Records, r => r.Command == "DrawText" && r.Detail == "存储为：");

            // SelectFolder mode in Chinese
            dialog.Mode = MacFileDialogMode.SelectFolder;
            RecordingCanvas zhFolder = LayoutAndRender(dialog, 780f, 480f, MacTheme.Light(MacVisualStyle.Classic));
            Assert.Contains(zhFolder.Records, r => r.Command == "DrawText" && r.Detail == "选择");

            // Search no-match empty state in Chinese
            dialog.SearchQuery = "definitely-not-found";
            RecordingCanvas zhNoMatch = LayoutAndRender(dialog, 780f, 480f, MacTheme.Light(MacVisualStyle.Classic));
            Assert.Contains(zhNoMatch.Records, r => r.Command == "DrawText" && r.Detail == "未找到匹配文件");
        });
    }

    [Fact]
    public void MacAlertDialog_MacSearchField_MacFileUploadDragger_MacEmptyState_LocalizeAndRespectOverrides()
    {
        RunWithLanguageRestore(() =>
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;

            // 1. MacAlertDialog
            var defaultAlert = new MacAlertDialog();
            Assert.Equal("Alert", defaultAlert.Title);
            Assert.Equal("OK", defaultAlert.PrimaryButtonText);

            var customAlert = new MacAlertDialog("Delete File?", "Cannot undo.", primaryButtonText: "Keep");

            // 2. MacSearchField
            var defaultSearch = new MacSearchField();
            Assert.Equal("Search", defaultSearch.Placeholder);
            RecordingCanvas enSearchCanvas = LayoutAndRender(defaultSearch, 220f, 30f, MacTheme.Light());
            Assert.Contains(enSearchCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Search");

            var customSearch = new MacSearchField("Filter logs...");

            // 3. MacFileUploadDragger
            var defaultDragger = new MacFileUploadDragger();
            Assert.Equal("Drop files here or click to browse", defaultDragger.Title);
            Assert.Equal("Browse Files\u2026", defaultDragger.BrowseButtonText);

            var customDragger = new MacFileUploadDragger("Upload Photos", "JPEG only");

            // 4. MacEmptyState
            var defaultEmpty = new MacEmptyState();
            Assert.Equal("No Items", defaultEmpty.Title);

            var customEmpty = new MacEmptyState("No Messages");

            // Switch all to Chinese and verify dynamic updates + preserved custom overrides
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;

            Assert.Equal("提示", defaultAlert.Title);
            Assert.Equal("好", defaultAlert.PrimaryButtonText);
            RecordingCanvas zhAlertCanvas = LayoutAndRender(defaultAlert, 320f, 220f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhAlertCanvas.Records, r => r.Command == "DrawText" && r.Detail == "提示");
            Assert.Contains(zhAlertCanvas.Records, r => r.Command == "DrawText" && r.Detail == "好");
            Assert.Equal("Delete File?", customAlert.Title);
            Assert.Equal("Keep", customAlert.PrimaryButtonText);

            Assert.Equal("搜索", defaultSearch.Placeholder);
            RecordingCanvas zhSearchCanvas = LayoutAndRender(defaultSearch, 220f, 30f, MacTheme.Dark());
            Assert.Contains(zhSearchCanvas.Records, r => r.Command == "DrawText" && r.Detail == "搜索");
            Assert.Equal("Filter logs...", customSearch.Placeholder);

            Assert.Equal("拖放文件到此处或点击浏览", defaultDragger.Title);
            Assert.Equal("浏览文件\u2026", defaultDragger.BrowseButtonText);
            RecordingCanvas zhDraggerCanvas = LayoutAndRender(defaultDragger, 400f, 180f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhDraggerCanvas.Records, r => r.Command == "DrawText" && r.Detail == "拖放文件到此处或点击浏览");
            Assert.Contains(zhDraggerCanvas.Records, r => r.Command == "DrawText" && r.Detail == "浏览文件\u2026");
            Assert.Equal("Upload Photos", customDragger.Title);
            Assert.Equal("JPEG only", customDragger.Subtitle);

            Assert.Equal("暂无项目", defaultEmpty.Title);
            RecordingCanvas zhEmptyCanvas = LayoutAndRender(defaultEmpty, 360f, 220f, MacTheme.Light(MacVisualStyle.LiquidGlass));
            Assert.Contains(zhEmptyCanvas.Records, r => r.Command == "DrawText" && r.Detail == "暂无项目");
            Assert.Equal("No Messages", customEmpty.Title);
        });
    }

    [Fact]
    public void DataAndTreeControls_DynamicallyLocalizeDefaults_WhilePreservingExplicitOverrides()
    {
        RunWithLanguageRestore(() =>
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;

            // 1. MacTreeView
            var tree = new MacTreeView();
            RecordingCanvas enTree = LayoutAndRender(tree, 300f, 200f, MacTheme.Light());
            Assert.Contains(enTree.Records, r => r.Command == "DrawText" && r.Detail == "No Items");

            tree.FilterText = "missing";
            RecordingCanvas enTreeFiltered = LayoutAndRender(tree, 300f, 200f, MacTheme.Light());
            Assert.Contains(enTreeFiltered.Records, r => r.Command == "DrawText" && r.Detail == "No matching items");

            // 2. MacTreeSelect
            var defaultTreeSelect = new MacTreeSelect();
            var customTreeSelect = new MacTreeSelect("Choose folder");
            Assert.Equal("Select...", defaultTreeSelect.Placeholder);
            Assert.Equal("Search...", defaultTreeSelect.SearchPlaceholder);

            // 3. MacTreeDataGrid
            var treeGrid = new MacTreeDataGrid();
            RecordingCanvas enTreeGrid = LayoutAndRender(treeGrid, 360f, 200f, MacTheme.Light());
            Assert.Contains(enTreeGrid.Records, r => r.Command == "DrawText" && r.Detail == "Name");
            Assert.Contains(enTreeGrid.Records, r => r.Command == "DrawText" && r.Detail == "No Items");

            // 4. MacVirtualListView
            var virtualList = new MacVirtualListView { ItemCount = 0 };
            RecordingCanvas enVList = LayoutAndRender(virtualList, 320f, 200f, MacTheme.Light());
            Assert.Contains(enVList.Records, r => r.Command == "DrawText" && r.Detail == "No Items");

            // 5. MacDataGrid
            var dataGrid = new MacDataGrid();
            dataGrid.AddColumn(new MacDataGridColumn("Name", "Name", 180f));
            RecordingCanvas enGridEmpty = LayoutAndRender(dataGrid, 360f, 200f, MacTheme.Light());
            Assert.Contains(enGridEmpty.Records, r => r.Command == "DrawText" && r.Detail == "No Items");

            dataGrid.SetFilter("no-such-row");
            RecordingCanvas enGridNoMatch = LayoutAndRender(dataGrid, 360f, 200f, MacTheme.Light());
            Assert.Contains(enGridNoMatch.Records, r => r.Command == "DrawText" && r.Detail == "No Matching Results");

            // Switch live to Simplified Chinese
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;

            RecordingCanvas zhTreeFiltered = LayoutAndRender(tree, 300f, 200f, MacTheme.Dark());
            Assert.Contains(zhTreeFiltered.Records, r => r.Command == "DrawText" && r.Detail == "无匹配项");
            tree.FilterText = string.Empty;
            RecordingCanvas zhTree = LayoutAndRender(tree, 300f, 200f, MacTheme.Dark());
            Assert.Contains(zhTree.Records, r => r.Command == "DrawText" && r.Detail == "暂无项目");

            Assert.Equal("请选择...", defaultTreeSelect.Placeholder);
            Assert.Equal("搜索...", defaultTreeSelect.SearchPlaceholder);
            Assert.Equal("Choose folder", customTreeSelect.Placeholder);

            RecordingCanvas zhTreeGrid = LayoutAndRender(treeGrid, 360f, 200f, MacTheme.Dark());
            Assert.Contains(zhTreeGrid.Records, r => r.Command == "DrawText" && r.Detail == "名称");
            Assert.Contains(zhTreeGrid.Records, r => r.Command == "DrawText" && r.Detail == "暂无项目");

            RecordingCanvas zhVListEmpty = LayoutAndRender(virtualList, 320f, 200f, MacTheme.Dark());
            Assert.Contains(zhVListEmpty.Records, r => r.Command == "DrawText" && r.Detail == "暂无项目");
            virtualList.ItemCount = 1;
            RecordingCanvas zhVListItem = LayoutAndRender(virtualList, 320f, 200f, MacTheme.Dark());
            Assert.Contains(zhVListItem.Records, r => r.Command == "DrawText" && r.Detail == "项目 1");

            RecordingCanvas zhGridNoMatch = LayoutAndRender(dataGrid, 360f, 200f, MacTheme.Dark());
            Assert.Contains(zhGridNoMatch.Records, r => r.Command == "DrawText" && r.Detail == "无匹配结果");
            dataGrid.SetFilter(null);
            RecordingCanvas zhGridEmpty = LayoutAndRender(dataGrid, 360f, 200f, MacTheme.Dark());
            Assert.Contains(zhGridEmpty.Records, r => r.Command == "DrawText" && r.Detail == "暂无项目");

            // Explicit overrides remain intact when language changes
            tree.EmptyText = "Custom Tree Empty";
            treeGrid.EmptyText = "Custom Grid Empty";
            virtualList.ItemCount = 0;
            virtualList.EmptyText = "Custom List Empty";
            dataGrid.EmptyText = "Custom DataGrid Empty";
            dataGrid.NoResultsText = "Custom No Matches";

            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            Assert.Equal("Custom Tree Empty", tree.EmptyText);
            Assert.Equal("Custom Grid Empty", treeGrid.EmptyText);
            Assert.Equal("Custom List Empty", virtualList.EmptyText);
            Assert.Equal("Custom DataGrid Empty", dataGrid.EmptyText);
            Assert.Equal("Custom No Matches", dataGrid.NoResultsText);
        });
    }
}
