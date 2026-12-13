using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.Integration;

public sealed class AllControlsQuadThemeSmokeTests
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private sealed class ControlSmokeEntry
    {
        public ControlSmokeEntry(string name, Func<MacTheme, MacElement> factory, float width, float height)
        {
            Name = name;
            Factory = factory;
            Width = width;
            Height = height;
        }

        public string Name { get; }
        public Func<MacTheme, MacElement> Factory { get; }
        public float Width { get; }
        public float Height { get; }
    }

    private static MacImageSource CreateSampleBitmap(string label)
    {
        return MacImageSource.CreateGradientBitmap(
            48,
            36,
            MacColor.FromHex("#007AFF"),
            MacColor.FromHex("#AF52DE"),
            label);
    }

    private static MacChart CreateChart(MacChartType chartType)
    {
        var chart = new MacChart(
            title: "Telemetry (" + chartType + ")",
            subtitle: "Quarterly Overview",
            chartType: chartType)
        {
            ShowLegend = true,
            ShowGridLines = true,
            ShowDataPoints = true,
            ShowTooltipOnHover = true,
            DonutInnerRatio = 0.56f
        };

        if (chartType == MacChartType.Pie || chartType == MacChartType.Donut)
        {
            chart.AddSeries("Storage", new[]
            {
                new MacChartPoint("Apps", 120, MacSystemColors.SystemBlue.Light),
                new MacChartPoint("Media", 85, MacSystemColors.SystemPurple.Light),
                new MacChartPoint("Docs", 45, MacSystemColors.SystemGreen.Light),
                new MacChartPoint("System", 50, MacSystemColors.SystemOrange.Light)
            });
        }
        else
        {
            chart
                .AddSeries("Revenue", new[]
                {
                    new MacChartPoint("Q1", 120),
                    new MacChartPoint("Q2", 185),
                    new MacChartPoint("Q3", 240),
                    new MacChartPoint("Q4", 310)
                }, MacSystemColors.SystemBlue.Light)
                .AddSeries("Expenses", new[]
                {
                    new MacChartPoint("Q1", 70),
                    new MacChartPoint("Q2", 95),
                    new MacChartPoint("Q3", 115),
                    new MacChartPoint("Q4", 140)
                }, MacSystemColors.SystemGreen.Light);
        }

        return chart;
    }

    private static IReadOnlyList<ControlSmokeEntry> BuildFullControlRegistry()
    {
        return new ControlSmokeEntry[]
        {
            // -----------------------------------------------------------------
            // Wave 0: Core macOS Shell, Controls & Base Layout Panels
            // -----------------------------------------------------------------
            new("MacWindowRoot", theme =>
            {
                var root = new MacWindowRoot(theme);
                root.TitleBar.Title = "MacUI.Sharp";
                root.TitleBar.Subtitle = "Smoke Shell";
                root.Sidebar = new MacSidebar()
                    .AddItem(new MacSidebarItem("home", "Home", MacIconGlyph.Overview, Section: "Main"));
                root.Content = new MacCard("Dashboard", "Ready") { Content = new MacLabel("Content") };
                return root;
            }, 900f, 600f),

            new("MacTitleBar", _ => new MacTitleBar
            {
                Title = "Studio Window",
                Subtitle = "macOS Sequoia & Tahoe",
                TrailingContent = new MacToolbar().AddItem(new MacPushButton("Run", MacButtonVariant.Glass, ControlSize.Small))
            }, 720f, 52f),

            new("MacTrafficLights", _ => new MacTrafficLights(), 72f, 24f),

            new("MacToolbar", _ => new MacToolbar()
                .AddItem(new MacPushButton("Build", MacButtonVariant.Secondary, ControlSize.Small))
                .AddDivider()
                .AddSpacer()
                .AddItem(new MacPushButton("Deploy", MacButtonVariant.Primary, ControlSize.Small)), 420f, 40f),

            new("MacSidebar", _ => new MacSidebar()
                .AddItem(new MacSidebarItem("overview", "Overview", MacIconGlyph.Overview, Badge: "4", Section: "Workspace"))
                .AddItem(new MacSidebarItem("settings", "Settings", MacIconGlyph.Settings, Section: "System")), 228f, 360f),

            new("MacTabView", _ => new MacTabView()
                .AddTab("general", "General", new MacLabel("General Tab Content"))
                .AddTab("advanced", "Advanced", new MacLabel("Advanced Tab Content")), 420f, 180f),

            new("MacPushButton", _ => new MacPushButton("Apply Changes", MacButtonVariant.Primary) { Icon = MacIconGlyph.Sparkles }, 160f, 32f),
            new("MacSwitch", _ => new MacSwitch(isOn: true, label: "Liquid Glass"), 160f, 30f),
            new("MacCheckBox", _ => new MacCheckBox("Enable Hardware Acceleration", isChecked: true), 240f, 28f),
            new("MacRadioButton", _ => new MacRadioButton("Classic Sequoia", groupName: "smoke-style", isSelected: true), 180f, 28f),
            new("MacSegmentedControl", _ => new MacSegmentedControl("Day", "Week", "Month", "Year"), 280f, 32f),
            new("MacSlider", _ => new MacSlider(0, 100, 62) { ShowTicks = true, TickCount = 5 }, 240f, 36f),
            new("MacTextField", _ => new MacTextField("Enter project name") { Text = "MacUI.Sharp" }, 260f, 32f),
            new("MacSearchField", _ => new MacSearchField("Search controls...") { Text = "Glass" }, 240f, 30f),
            new("MacLabel", _ => new MacLabel("Photorealistic Apple macOS UI", MacTypographyRole.Title2), 320f, 40f),
            new("MacCard", _ => new MacCard("Storage Summary", "Macintosh HD") { Content = new MacLabel("512 GB Available") }, 340f, 140f),
            new("MacGlassPanel", _ => new MacGlassPanel("Liquid Glass", "Frosted Vibrancy") { Content = new MacLabel("Specular rim + blur") }, 340f, 140f),
            new("MacProgressBar", _ => new MacProgressBar(68, 100), 240f, 14f),
            new("MacProgressRing", _ => new MacProgressRing(24f, isAnimating: true), 32f, 32f),
            new("MacCapacityIndicator", _ => new MacCapacityIndicator(74, 100, isSegmented: true) { SegmentCount = 10 }, 240f, 18f),

            new("MacListView", _ => new MacListView()
                .AddItem(new MacListItem("doc", "Documents", "24 items", "1.4 GB", MacIconGlyph.Folder))
                .AddItem(new MacListItem("dl", "Downloads", "12 items", "620 MB", MacIconGlyph.Folder)), 320f, 180f),

            new("MacAlertDialog", _ => new MacAlertDialog(
                "Reset Workspace?",
                "Unsaved layout tweaks will be discarded.",
                primaryButtonText: "Keep",
                secondaryButtonText: "Cancel",
                destructiveButtonText: "Reset",
                icon: MacIconGlyph.Warning), 340f, 240f),

            new("MacSheet", _ => new MacSheet("Export Package", "Choose output preset")
            {
                Content = new MacLabel("Retina 2x PNG + Vector Metadata"),
                Footer = new MacPushButton("Export", MacButtonVariant.Primary)
            }, 460f, 240f),

            new("MacTooltip", _ => new MacTooltip("Toggle Dark Mode", shortcut: "\u21E7\u2318D"), 220f, 32f),
            new("MacScrollBar", _ => new MacScrollBar { ViewportSize = 180f, ExtentSize = 900f, Offset = 220f, AutoHide = false }, 12f, 200f),

            new("MacStackPanel", _ => new MacStackPanel(MacOrientation.Vertical, spacing: 8f)
                .AddRange(new MacLabel("Stack Header"), new MacPushButton("Action", MacButtonVariant.Secondary)), 260f, 100f),

            new("MacGrid", _ =>
            {
                var grid = new MacGrid { ColumnSpacing = 8f, RowSpacing = 8f };
                grid.Columns.Add(MacGridLength.Star(1f));
                grid.Columns.Add(MacGridLength.Star(1f));
                grid.Rows.Add(MacGridLength.Auto);
                grid.Rows.Add(MacGridLength.Star(1f));
                grid.Add(new MacLabel("Top Left"), 0, 0);
                grid.Add(new MacLabel("Top Right"), 0, 1);
                grid.Add(new MacPushButton("Spanned Footer", MacButtonVariant.Primary), 1, 0, rowSpan: 1, colSpan: 2);
                return grid;
            }, 320f, 120f),

            new("MacDockPanel", _ =>
            {
                var dock = new MacDockPanel { LastChildFill = true };
                dock.Add(new MacLabel("Top Header") { Height = 28f }, MacDock.Top);
                dock.Add(new MacLabel("Side") { Width = 90f }, MacDock.Left);
                dock.Add(new MacCard("Center Fill", "Docked body"), MacDock.Right);
                return dock;
            }, 380f, 180f),

            new("MacScrollViewer", _ => new MacScrollViewer
            {
                Content = new MacStackPanel(MacOrientation.Vertical, spacing: 6f)
                    .AddRange(
                        new MacLabel("Scrollable Line 1") { Height = 60f },
                        new MacLabel("Scrollable Line 2") { Height = 60f },
                        new MacLabel("Scrollable Line 3") { Height = 60f })
            }, 280f, 120f),

            new("MacResizablePane", _ => new MacResizablePane
            {
                SidePane = new MacLabel("Navigator"),
                MainContent = new MacLabel("Document Editor"),
                PaneWidth = 140f,
                MinPaneWidth = 100f,
                MaxPaneWidth = 260f
            }, 420f, 180f),

            // -----------------------------------------------------------------
            // Wave 1: Extended Layout, Display, Images, Buttons, Feedback & Indicators
            // -----------------------------------------------------------------
            new("MacWrapPanel", _ => new MacWrapPanel(MacOrientation.Horizontal, itemSpacing: 6f, lineSpacing: 6f)
                .AddRange(new MacTag("Alpha", MacTagColor.Blue), new MacTag("Beta", MacTagColor.Purple), new MacTag("Gamma", MacTagColor.Green)), 240f, 80f),

            new("MacUniformGrid", _ => new MacUniformGrid(columns: 2, rows: 2, spacing: 6f)
                .AddRange(new MacLabel("Cell 1"), new MacLabel("Cell 2"), new MacLabel("Cell 3"), new MacLabel("Cell 4")), 240f, 100f),

            new("MacViewbox", _ => new MacViewbox(new MacPushButton("Scaled Button", MacButtonVariant.Primary) { Width = 140f, Height = 32f }, MacImageStretch.Uniform), 280f, 80f),

            new("MacBorder", _ => new MacBorder(new MacLabel("Bordered Content"))
            {
                Background = new MacSolidBrush(MacColor.FromRgba(0, 122, 255, 0.10)),
                BorderColor = MacColor.FromHex("#007AFF"),
                BorderThickness = 1.5f,
                CornerRadius = new MacCornerRadius(12f),
                Padding = new MacThickness(10f)
            }, 240f, 70f),

            new("MacDivider", _ => new MacDivider(MacOrientation.Horizontal, label: "OR"), 260f, 22f),
            new("MacGroupBox", _ => new MacGroupBox("Display Preferences", new MacCheckBox("True Tone", isChecked: true)), 320f, 110f),

            new("MacExpander", _ =>
            {
                var exp = new MacExpander("Network Details", new MacLabel("TLS 1.3 + HTTP/3 Enabled"), isExpanded: true, subtitle: "Proxies & DNS");
                exp.SnapAnimation();
                return exp;
            }, 340f, 140f),

            new("MacWatermark", _ => new MacWatermark("CONFIDENTIAL", new MacCard("Spec", "Draft") { Content = new MacLabel("Internal review") }), 320f, 160f),
            new("MacImage", _ => new MacImage(CreateSampleBitmap("smoke-macimage"), MacImageStretch.UniformToFill) { CornerRadius = new MacCornerRadius(10f) }, 160f, 120f),
            new("MacImagePreview", _ => new MacImagePreview(CreateSampleBitmap("smoke-preview"), "Wallpaper Preview"), 480f, 340f),

            new("MacIconButton", _ => new MacIconButton(MacIconGlyph.Settings, ControlSize.Regular, isCircular: true, showBackground: true, tooltipText: "Settings"), 36f, 36f),
            new("MacBackButton", _ => new MacBackButton("Settings", ControlSize.Regular) { ShowBackground = true }, 120f, 32f),
            new("MacHelpButton", _ => new MacHelpButton(ControlSize.Regular), 28f, 28f),
            new("MacDisclosureButton", _ => new MacDisclosureButton(isExpanded: true, showCircularBezel: true), 28f, 28f),
            new("MacToggleButton", _ => new MacToggleButton("Bold", MacIconGlyph.Sparkles, isChecked: true), 110f, 30f),

            new("MacToggleButtonGroup", _ =>
            {
                var group = new MacToggleButtonGroup()
                    .AddOption("left", "Left")
                    .AddOption("center", "Center")
                    .AddOption("right", "Right");
                group.SelectedId = "center";
                return group;
            }, 240f, 32f),

            new("MacRepeatButton", _ => new MacRepeatButton("Hold +", MacIconGlyph.Plus), 120f, 30f),
            new("MacSplitButton", _ => new MacSplitButton("Build", MacIconGlyph.Sparkles, MacButtonVariant.Primary), 140f, 32f),
            new("MacDropDownButton", _ => new MacDropDownButton("Export", MacIconGlyph.Layers, ControlSize.Regular, showChevron: true), 140f, 32f),
            new("MacHyperlinkButton", _ => new MacHyperlinkButton("Apple Human Interface Guidelines", "https://developer.apple.com/design/"), 260f, 28f),
            new("MacFloatButton", _ => new MacFloatButton(MacIconGlyph.Plus, label: "Compose", diameter: 44f) { BadgeText = "3" }, 150f, 48f),
            new("MacStepper", _ => new MacStepper(value: 5, minimum: 0, maximum: 10, step: 1), 22f, 32f),

            new("MacBadge", _ => new MacBadge(12, MacBadgeVariant.Danger) { Content = new MacPushButton("Notifications", MacButtonVariant.Secondary) }, 150f, 40f),
            new("MacAvatar", _ => new MacAvatar("Ada Lovelace", size: 40f, status: MacAvatarStatus.Online), 48f, 48f),

            new("MacAvatarGroup", _ => new MacAvatarGroup(
                new MacAvatar("Alice Chen"),
                new MacAvatar("Bob Smith"),
                new MacAvatar("Carol Wu"),
                new MacAvatar("David Park"))
            {
                MaxVisible = 3,
                AvatarSize = 32f
            }, 200f, 44f),

            new("MacTag", _ => new MacTag("Liquid Glass", MacTagColor.Blue, isClosable: true, icon: MacIconGlyph.Sparkles), 160f, 28f),
            new("MacAlertBanner", _ => new MacAlertBanner("Update Available", "macOS Tahoe 26.1 is ready.", MacAlertSeverity.Info, isClosable: true, actionText: "Update"), 460f, 76f),
            new("MacEmptyState", _ => new MacEmptyState("No Projects", "Create a workspace to begin.", MacIconGlyph.Folder, "New Project"), 380f, 240f),
            new("MacResultView", _ => new MacResultView(MacAlertSeverity.Success, "Deployment Complete", "All checks passed.", "Done", "Logs"), 400f, 280f),
            new("MacSkeleton", _ => new MacSkeleton(MacSkeletonShape.TextLines, lineCount: 3), 240f, 80f),
            new("MacRatingIndicator", _ => new MacRatingIndicator(value: 3.5, maxRating: 5, allowHalfStars: true), 140f, 28f),
            new("MacRelevanceIndicator", _ => new MacRelevanceIndicator(value: 0.72, barCount: 12), 120f, 18f),
            new("MacRangeSlider", _ => new MacRangeSlider(0, 100, 20, 80), 240f, 32f),
            new("MacBatteryIndicator", _ => new MacBatteryIndicator(level: 85, isCharging: true, showPercentage: true), 110f, 24f),
            new("MacSignalIndicator", _ => new MacSignalIndicator(strength: 4, maxBars: 4, style: MacSignalStyle.WifiArcs), 30f, 22f),

            // -----------------------------------------------------------------
            // Wave 2: Menus, Overlays, Selectors, Advanced Inputs, Notifications, Drawer & Tour
            // -----------------------------------------------------------------
            new("MacPopup", _ => new MacPopup(new MacLabel("Floating Popup Body")), 240f, 90f),
            new("MacPopover", _ => new MacPopover("Display Profile", new MacLabel("P3 Wide Color Gamut")) { Subtitle = "Calibrated", ShowArrow = true }, 260f, 130f),

            new("MacContextMenu", _ =>
            {
                var menu = new MacContextMenu();
                menu.AddItem("Copy", shortcutText: "\u2318C", icon: MacIconGlyph.Layers, isChecked: true);
                menu.AddSeparator();
                menu.AddItem("Delete", isDestructive: true, shortcutText: "\u232B");
                return menu;
            }, 220f, 120f),

            new("MacMenuBar", _ =>
            {
                var bar = new MacMenuBar();
                bar.AddMenu(new MacMenuBarItem("MacUI", new[] { MacMenuItem.Action("About MacUI.Sharp") }, isAppMenu: true));
                bar.AddMenu("File", new[] { MacMenuItem.Action("New Window", shortcutText: "\u2318N") });
                bar.AddMenu("Edit", new[] { MacMenuItem.Action("Copy", shortcutText: "\u2318C") });
                return bar;
            }, 640f, MacMenuBar.DefaultHeight),

            new("MacCommandPalette", _ => new MacCommandPalette(new[]
            {
                new MacCommandPaletteItem("theme", "Toggle Dark Mode", "Appearance", "\u21E7\u2318D", MacIconGlyph.Sparkles),
                new MacCommandPaletteItem("settings", "Open Settings", "Preferences", "\u2318,", MacIconGlyph.Settings)
            }), 600f, 280f),

            new("MacPopUpButton", _ =>
            {
                var pop = new MacPopUpButton("Region")
                    .AddItem("us", "United States")
                    .AddItem("jp", "Japan");
                pop.Select(0);
                return pop;
            }, 220f, 32f),

            new("MacComboBox", _ =>
            {
                var combo = new MacComboBox("Engine")
                    .AddItem("skia", "Skia")
                    .AddItem("metal", "Metal");
                combo.Select(0);
                return combo;
            }, 220f, 32f),

            new("MacEditableComboBox", _ => new MacEditableComboBox("Font Family")
                .AddItem("sf", "SF Pro")
                .AddItem("mono", "SF Mono"), 240f, 32f),

            new("MacAutoCompleteBox", _ =>
            {
                var auto = new MacAutoCompleteBox("Search cities...");
                auto.AddItems(new[] { "Cupertino", "San Francisco", "Santa Clara" });
                auto.Text = "Cupertino";
                return auto;
            }, 240f, 32f),

            new("MacMultiSelect", _ =>
            {
                var ms = new MacMultiSelect("Targets")
                    .AddItem("net48", ".NET 4.8")
                    .AddItem("net8", ".NET 8")
                    .AddItem("net11", ".NET 11");
                ms.ToggleValue("net48");
                ms.ToggleValue("net8");
                return ms;
            }, 300f, 36f),

            new("MacTagInput", _ =>
            {
                var ti = new MacTagInput("Add tag...");
                ti.AddTag("macOS");
                ti.AddTag("LiquidGlass");
                return ti;
            }, 300f, 44f),

            new("MacCheckBoxList", _ =>
            {
                var cbl = new MacCheckBoxList { ShowSelectAll = true }
                    .AddItem("audio", "Spatial Audio", "Head tracking")
                    .AddItem("hdr", "HDR Video", "Dolby Vision");
                cbl.ToggleItem("audio");
                return cbl;
            }, 300f, 180f),

            new("MacTransfer", _ =>
            {
                var tr = new MacTransfer("Available", "Active");
                tr.SetSourceItems(new[] { new MacSelectOption("git", "Git"), new MacSelectOption("docker", "Docker") });
                tr.SetTargetItems(new[] { new MacSelectOption("lsp", "C# LSP") });
                return tr;
            }, 620f, 280f),

            new("MacTextArea", _ => new MacTextArea("Write notes...")
            {
                Text = "Line One\nLine Two\nLine Three",
                ShowLineNumbers = true,
                WordWrap = true
            }, 360f, 140f),

            new("MacNumericUpDown", _ => new MacNumericUpDown(42.5, 0, 100, 2.5, 2) { Prefix = "$", Suffix = " USD" }, 180f, 34f),

            new("MacOtpInput", _ => new MacOtpInput(length: 6) { Code = "482910" }, 340f, 64f),

            new("MacFileUploadDragger", _ =>
            {
                var dragger = new MacFileUploadDragger("Drop Files Here", "PNG or PDF") { IsDragOver = true };
                dragger.AddFiles(new[] { "/Workspace/icon.png", "/Workspace/spec.pdf" });
                return dragger;
            }, 400f, 200f),

            new("MacSearchHighlightText", _ => new MacSearchHighlightText("macOS Tahoe Liquid Glass for macOS apps.", "macOS"), 380f, 36f),

            new("MacSelectableText", _ =>
            {
                var st = new MacSelectableText("Photorealistic Apple macOS UI");
                st.SelectAll();
                return st;
            }, 320f, 36f),

            new("MacToastManager", _ =>
            {
                var tm = new MacToastManager();
                tm.Show("Sync Complete", MacAlertSeverity.Success, durationSeconds: 10.0);
                tm.Warning("Low Disk Space", durationSeconds: 10.0);
                for (int i = 0; i < 30; i++)
                    tm.OnAnimationTick(0.016);
                return tm;
            }, 800f, 400f),

            new("MacNotificationCenter", _ =>
            {
                var nc = new MacNotificationCenter();
                nc.Show("Build Succeeded", "All 5 target frameworks compiled cleanly.", MacAlertSeverity.Success, durationSeconds: 10.0);
                for (int i = 0; i < 30; i++)
                    nc.OnAnimationTick(0.016);
                return nc;
            }, 800f, 400f),

            new("MacDrawer", _ =>
            {
                var dr = new MacDrawer("Inspector", "Configure element properties", MacDrawerPlacement.Right)
                {
                    DrawerSize = 300f,
                    Content = new MacLabel("Drawer Body"),
                    Footer = new MacPushButton("Done", MacButtonVariant.Primary)
                };
                dr.Open();
                for (int i = 0; i < 60; i++)
                    dr.OnAnimationTick(0.016);
                return dr;
            }, 840f, 520f),

            new("MacTourOverlay", _ =>
            {
                var tour = new MacTourOverlay();
                tour.Start(new[]
                {
                    new MacTourStep("Sidebar", "Navigate workspaces here.", new MacRect(24f, 80f, 180f, 200f), MacPopupPlacement.RightStart),
                    new MacTourStep("Publish", "Ship releases cleanly.", new MacRect(620f, 30f, 120f, 34f), MacPopupPlacement.BottomEnd)
                });
                return tour;
            }, 840f, 520f),

            new("MacPopupLayer", _ =>
            {
                var layer = new MacPopupLayer();
                layer.Measure(new MacSize(640f, 400f));
                layer.Arrange(new MacRect(0f, 0f, 640f, 400f));
                layer.Open(new MacPopup(new MacLabel("Layered Popup")), new MacRect(80f, 60f, 120f, 30f));
                return layer;
            }, 640f, 400f),

            // -----------------------------------------------------------------
            // Wave 3: Pickers, Navigation, Collapse, Showcase & Markdown
            // -----------------------------------------------------------------
            new("MacCalendar", _ =>
            {
                var cal = new MacCalendar { DisplayMonth = new DateTime(2024, 2, 1) };
                cal.SelectDate(new DateTime(2024, 2, 29));
                return cal;
            }, 280f, 290f),

            new("MacDatePicker", _ => new MacDatePicker(new DateTime(2026, 4, 15), MacDatePickerStyle.Combined), 220f, 34f),

            new("MacDateRangePicker", _ =>
            {
                var drp = new MacDateRangePicker();
                drp.SetRange(new DateTime(2026, 4, 1), new DateTime(2026, 4, 15));
                return drp;
            }, 300f, 34f),

            new("MacTimePicker", _ => new MacTimePicker(new TimeSpan(9, 41, 0), MacTimePickerStyle.GraphicalClock) { ShowSeconds = true }, 200f, 200f),
            new("MacColorWell", _ => new MacColorWell(MacColor.FromArgb(180, 0, 122, 255)) { ShowHexLabel = true, ShowAlphaCheckerboard = true }, 130f, 30f),
            new("MacColorPicker", _ => new MacColorPicker(MacSystemColors.SystemBlue.Light), 264f, 320f),
            new("MacColorView", _ => new MacColorView(MacSystemColors.SystemPurple.Light), 264f, 320f),

            new("MacBreadcrumb", _ => new MacBreadcrumb { ShowBackground = true }
                .AddItem("root", "Macintosh HD", MacIconGlyph.Folder)
                .AddItem("src", "MacUI.Sharp")
                .AddItem("ui", "Controls"), 480f, 34f),

            new("MacPagination", _ => new MacPagination(totalItems: 128, pageSize: 10, currentPage: 6) { ShowTotalText = true }, 620f, 36f),

            new("MacSteps", _ =>
            {
                var steps = new MacSteps(MacOrientation.Horizontal, clickable: true)
                    .AddStep("Account", "Sign in")
                    .AddStep("Theme", "Choose style")
                    .AddStep("Ready", "Launch");
                steps.Next();
                return steps;
            }, 600f, 100f),

            new("MacPageHeader", _ => new MacPageHeader("Appearance", "Configure Liquid Glass", showBackButton: true, backLabel: "Settings")
            {
                BadgeContent = new MacTag("26", MacTagColor.Purple),
                TrailingContent = new MacPushButton("Reset", MacButtonVariant.Secondary)
            }, 680f, 84f),

            new("MacCollapse", _ =>
            {
                var col = new MacCollapse(accordion: false, bordered: true)
                    .AddItem("gen", "General", new MacLabel("General preferences"), subtitle: "Defaults", expanded: true, icon: MacIconGlyph.Settings)
                    .AddItem("net", "Network", new MacLabel("DNS & Proxies"), expanded: false);
                col.SnapAnimations();
                return col;
            }, 440f, 220f),

            new("MacDescriptions", _ => new MacDescriptions("System Info", columns: 2, bordered: true)
                .AddItem("Chip", "Apple M4 Max")
                .AddItem("Memory", "64 GB Unified")
                .AddItem("Summary", "All checks verified", colSpan: 2), 520f, 180f),

            new("MacStatistic", _ => new MacStatistic("Active Users", 48250, prefix: "", suffix: " devs")
            {
                TrendText = "+18.4%",
                TrendDirection = MacTrendDirection.Up,
                Icon = MacIconGlyph.Sparkles
            }, 260f, 120f),

            new("MacTimeline", _ => new MacTimeline(MacTimelineMode.Left)
                .AddItem("Compiled", "5 TFMs", "09:41", MacSystemColors.SystemBlue.Light, MacIconGlyph.Sparkles)
                .AddItem("Verified", "Zero warnings", "09:42", MacSystemColors.SystemGreen.Light, MacIconGlyph.Check), 460f, 200f),

            new("MacPipsPager", _ => new MacPipsPager(pageCount: 6, selectedIndex: 2, orientation: MacOrientation.Horizontal), 160f, 28f),

            new("MacCarousel", _ =>
            {
                var car = new MacCarousel { ShowArrows = true, ShowPips = true }
                    .AddSlide(new MacCard("Slide 1", "Liquid Glass"))
                    .AddSlide(new MacCard("Slide 2", "Classic Sequoia"));
                car.SnapAnimation();
                return car;
            }, 460f, 220f),

            new("MacMarkdownView", _ => new MacMarkdownView(
                "# MacUI.Sharp\n\nPhotorealistic **macOS** UI with `LiquidGlass`.\n\n- Squircle geometry\n- Spring physics\n\n```csharp\nvar root = new MacWindowRoot();\n```"), 520f, 340f),

            // -----------------------------------------------------------------
            // Wave 4: DataGrid, TableView, Tree Controls, VirtualList, 6 Charts & Workspace
            // -----------------------------------------------------------------
            new("MacDataGrid", _ =>
            {
                var dg = new MacDataGrid { ShowGridLines = true, ShowSummaryRow = true };
                dg.AddColumn(new MacDataGridColumn("Name", "Name", 180f) { SummarySelector = rows => "Total: " + rows.Count.ToString(CultureInfo.InvariantCulture) });
                dg.AddColumn(new MacDataGridColumn("Value", "Value", 120f, MacTextAlignment.End));
                dg.AddItem(new MacDataGridRow(("Name", "Alpha"), ("Value", "100")));
                dg.AddItem(new MacDataGridRow(("Name", "Beta"), ("Value", "250")));
                return dg;
            }, 420f, 220f),

            new("MacTableView", _ => new MacTableView()
                .AddColumn("Name", "Name", 180f)
                .AddColumn("Team", "Team", 120f)
                .AddRow(("Name", "Alice"), ("Team", "Design"))
                .AddRow(("Name", "Bob"), ("Team", "Core")), 420f, 200f),

            new("MacTreeView", _ =>
            {
                var rootNode = new MacTreeNode("root", "MacUI.Sharp", MacIconGlyph.Folder) { IsExpanded = true };
                rootNode.AddChild("src", "Controls", MacIconGlyph.Folder);
                rootNode.AddChild("tests", "Tests", MacIconGlyph.Layers);
                var tv = new MacTreeView { ShowCheckBoxes = true, ShowIndentGuides = true };
                tv.AddRoot(rootNode);
                return tv;
            }, 320f, 220f),

            new("MacTreeDataGrid", _ =>
            {
                var tdg = new MacTreeDataGrid()
                    .AddColumn("name", "Name", 200f)
                    .AddColumn("size", "Size", 100f, MacTextAlignment.End);
                var folder = new MacTreeNode("src", "Source", MacIconGlyph.Folder, columnValues: new Dictionary<string, string> { ["size"] = "--" }) { IsExpanded = true };
                folder.AddChild(new MacTreeNode("file", "MacChart.cs", MacIconGlyph.Layers, columnValues: new Dictionary<string, string> { ["size"] = "48 KB" }));
                tdg.AddRoot(folder);
                return tdg;
            }, 420f, 220f),

            new("MacTreeSelect", _ =>
            {
                var ts = new MacTreeSelect("Select folder...");
                var node = new MacTreeNode("root", "Workspace", MacIconGlyph.Folder);
                node.AddChild("ui", "Controls");
                ts.AddRoot(node);
                return ts;
            }, 280f, 36f),

            new("MacVirtualListView", _ => new MacVirtualListView
            {
                ItemCount = 200,
                ItemHeight = 34f,
                AlternatingRows = true,
                TextProvider = i => "Virtual Row #" + i.ToString(CultureInfo.InvariantCulture),
                SubtitleProvider = i => "Partition " + (i % 8).ToString(CultureInfo.InvariantCulture)
            }, 380f, 240f),

            new("MacChart.Line", _ => CreateChart(MacChartType.Line), 500f, 300f),
            new("MacChart.Area", _ => CreateChart(MacChartType.Area), 500f, 300f),
            new("MacChart.Bar", _ => CreateChart(MacChartType.Bar), 500f, 300f),
            new("MacChart.StackedBar", _ => CreateChart(MacChartType.StackedBar), 500f, 300f),
            new("MacChart.Pie", _ => CreateChart(MacChartType.Pie), 500f, 300f),
            new("MacChart.Donut", _ => CreateChart(MacChartType.Donut), 500f, 300f),

            new("MacDockWorkspace", _ => new MacDockWorkspace()
                .AddPane(new MacDockPane("nav", "Navigator", new MacLabel("Tree"), MacDockZone.Left, MacIconGlyph.Folder, canClose: false))
                .AddPane(new MacDockPane("doc", "Program.cs", new MacLabel("Code"), MacDockZone.Center, MacIconGlyph.Layers, canClose: true))
                .AddPane(new MacDockPane("insp", "Inspector", new MacLabel("Props"), MacDockZone.Right, MacIconGlyph.Settings, canClose: false))
                .AddPane(new MacDockPane("log", "Console", new MacLabel("Output"), MacDockZone.Bottom, MacIconGlyph.Sparkles, canClose: true)), 900f, 560f),

            new("MacFileDialogView", _ => new MacFileDialogView(
                new VirtualFileSystemProvider(populateSampleData: true),
                MacFileDialogMode.OpenFile), 760f, 460f),

            new("MacChatView", _ =>
            {
                var chat = new MacChatView { ShowAvatars = true, ShowTimestamps = true, ShowInputBar = true };
                DateTime ts = new(2026, 4, 15, 9, 41, 0);
                chat.AddMessage(new MacChatMessage("1", "Sarah", "Ready for Wave 5 QA?", ts, isOutgoing: false, reactionEmoji: "\u2728"));
                chat.AddMessage(new MacChatMessage("2", "Alex", "All 100+ controls passing!", ts.AddMinutes(1), isOutgoing: true, status: MacChatMessageStatus.Read));
                return chat;
            }, 460f, 360f)
        };
    }

    [Fact]
    public void Registry_ContainsComprehensiveCoverageAcrossAllWavesAndChartTypes()
    {
        IReadOnlyList<ControlSmokeEntry> registry = BuildFullControlRegistry();
        Assert.True(registry.Count >= 115, $"Expected 115+ control entries, found {registry.Count}.");

        MacTheme probeTheme = MacTheme.Light(MacVisualStyle.LiquidGlass);
        var distinctTypes = new HashSet<Type>();
        var distinctNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (ControlSmokeEntry entry in registry)
        {
            Assert.True(distinctNames.Add(entry.Name), $"Duplicate registry name: {entry.Name}");
            MacElement element = entry.Factory(probeTheme);
            Assert.NotNull(element);
            distinctTypes.Add(element.GetType());
        }

        Assert.True(distinctTypes.Count >= 110, $"Expected 110+ distinct control & layout types, found {distinctTypes.Count}.");
    }

    [Theory]
    [InlineData(MacThemeMode.Light, MacVisualStyle.Classic)]
    [InlineData(MacThemeMode.Dark, MacVisualStyle.Classic)]
    [InlineData(MacThemeMode.Light, MacVisualStyle.LiquidGlass)]
    [InlineData(MacThemeMode.Dark, MacVisualStyle.LiquidGlass)]
    public void AllControls_QuadThemeSmoke_MeasureArrangeAnimateAndRenderWithBalancedSaveDepth(
        MacThemeMode mode,
        MacVisualStyle style)
    {
        MacTheme theme = MacTheme.Create(mode, style, MacAccentColor.Blue);
        IReadOnlyList<ControlSmokeEntry> registry = BuildFullControlRegistry();

        foreach (ControlSmokeEntry entry in registry)
        {
            MacElement element = entry.Factory(theme);

            if (element is MacWindowRoot root)
            {
                root.Theme = theme;
                root.Measure(new MacSize(entry.Width, entry.Height));
                root.Arrange(new MacRect(0f, 0f, entry.Width, entry.Height));
                root.StepAnimations(0.016);
                root.OnAnimationTick(0.016);
            }
            else
            {
                element.LocalTheme = theme;
                element.Measure(new MacSize(entry.Width, entry.Height));
                element.Arrange(new MacRect(0f, 0f, entry.Width, entry.Height));
                element.OnAnimationTick(0.016);
            }

            var canvas = new RecordingCanvas();
            element.Render(canvas);

            Assert.True(
                canvas.SaveDepth == 0,
                $"Control '{entry.Name}' leaked canvas Save/Restore depth ({canvas.SaveDepth}) under {mode} {style}.");

            Assert.True(
                canvas.Records.Count > 0,
                $"Control '{entry.Name}' emitted zero draw records under {mode} {style}.");
        }
    }

    [Theory]
    [InlineData(MacThemeMode.Light, MacVisualStyle.Classic)]
    [InlineData(MacThemeMode.Dark, MacVisualStyle.LiquidGlass)]
    public void CompositeBoard_RendersToRealSkiaSoftwareSurfaceAndExportsValidPng(
        MacThemeMode mode,
        MacVisualStyle style)
    {
        const int width = 960;
        const int height = 640;

        MacTheme theme = MacTheme.Create(mode, style, MacAccentColor.Blue);
        MacWindowRoot board = BuildCompositeShowcaseBoard(theme);

        // 1. Render onto real SkiaSurfaceHost.CreateSoftware(960, 640)
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(width, height);
        Assert.False(host.IsGpuAccelerated);
        Assert.Equal(width, host.PixelWidth);
        Assert.Equal(height, host.PixelHeight);

        board.StepAnimations(0.016);
        using (SkiaMacCanvas skiaCanvas = host.CreateCanvas())
        {
            board.RenderToCanvas(skiaCanvas, new MacSize(width, height));
        }

        host.Flush();
        byte[] bgra = host.CopyPixelsBgra();
        Assert.Equal(width * height * 4, bgra.Length);

        int opaqueCount = 0;
        var distinctColors = new HashSet<uint>();
        double luminanceSum = 0d;

        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte b = bgra[i];
            byte g = bgra[i + 1];
            byte r = bgra[i + 2];
            byte a = bgra[i + 3];
            if (a > 0)
            {
                opaqueCount++;
                luminanceSum += (0.2126 * r + 0.7152 * g + 0.0722 * b);
                if (distinctColors.Count < 512)
                {
                    distinctColors.Add(((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b);
                }
            }
        }

        Assert.True(opaqueCount > (width * height * 8) / 10, $"Expected >80% populated pixels, got {opaqueCount}.");
        Assert.True(distinctColors.Count >= 64, $"Expected rich color diversity (>=64), got {distinctColors.Count}.");

        double avgLuminance = luminanceSum / Math.Max(1, opaqueCount);
        if (mode == MacThemeMode.Light)
            Assert.True(avgLuminance > 140d, $"Expected bright Light theme board (>140), actual avg luminance {avgLuminance:F1}.");
        else
            Assert.True(avgLuminance < 110d, $"Expected dark Dark theme board (<110), actual avg luminance {avgLuminance:F1}.");

        // 2. Export PNG bytes via SkiaSnapshotExporter and verify header + decoded dimensions
        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(width, height),
            dpiScale: 1f,
            (canvas, size) => board.RenderToCanvas(canvas, size));

        Assert.NotNull(pngBytes);
        Assert.True(pngBytes.Length > 2048, $"Expected substantive PNG bytes, got {pngBytes.Length}.");

        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], pngBytes[i]);
        }

        using SKBitmap decoded = SKBitmap.Decode(pngBytes);
        Assert.NotNull(decoded);
        Assert.Equal(width, decoded.Width);
        Assert.Equal(height, decoded.Height);
        Assert.True(decoded.GetPixel(width / 2, height / 2).Alpha > 0);
    }

    private static MacWindowRoot BuildCompositeShowcaseBoard(MacTheme theme)
    {
        var root = new MacWindowRoot(theme);
        root.TitleBar.Title = "MacUI.Sharp Integration Board";
        root.TitleBar.Subtitle = theme.IsLiquidGlass ? "Liquid Glass Dark/Light" : "Classic Sequoia";
        root.TitleBar.TrailingContent = new MacToolbar()
            .AddItem(new MacSearchField("Search") { Width = 140f, Text = "macOS" })
            .AddDivider()
            .AddItem(new MacPushButton("Export", MacButtonVariant.Primary, ControlSize.Small) { Icon = MacIconGlyph.Sparkles });

        root.Sidebar = new MacSidebar()
            .AddItem(new MacSidebarItem("overview", "Overview", MacIconGlyph.Overview, Badge: "120", Section: "Showcase"))
            .AddItem(new MacSidebarItem("charts", "Analytics", MacIconGlyph.Sliders, Section: "Showcase"))
            .AddItem(new MacSidebarItem("grid", "Data Grid", MacIconGlyph.Layers, Section: "Data"))
            .AddItem(new MacSidebarItem("settings", "Settings", MacIconGlyph.Settings, Section: "System"));

        // Top row: Wave 0/1/2 interactive controls + indicators inside a Liquid Glass card
        var controlsStrip = new MacStackPanel(MacOrientation.Horizontal, spacing: 10f)
            .AddRange(
                new MacPushButton("Primary", MacButtonVariant.Primary),
                new MacSplitButton("Run", MacIconGlyph.Sparkles, MacButtonVariant.Secondary),
                new MacSwitch(isOn: true, label: "Glass"),
                new MacCheckBox("Verified", isChecked: true),
                new MacTag("Wave 5", MacTagColor.Purple, isClosable: true),
                new MacAvatar("Ada Lovelace", size: 30f, status: MacAvatarStatus.Online),
                new MacRatingIndicator(4.5, 5, allowHalfStars: true),
                new MacBatteryIndicator(92, isCharging: true, showPercentage: true),
                new MacSignalIndicator(4, 4, MacSignalStyle.WifiArcs));

        var metricsStrip = new MacUniformGrid(columns: 3, rows: 1, spacing: 10f)
            .AddRange(
                new MacStatistic("Controls", 115, suffix: "+") { TrendText = "+100%", TrendDirection = MacTrendDirection.Up },
                new MacGlassPanel("Progress", "Build Pipeline")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, spacing: 6f)
                        .AddRange(
                            new MacProgressBar(82, 100),
                            new MacCapacityIndicator(64, 100, isSegmented: true))
                },
                new MacCard("Color & Time", "Pickers")
                {
                    Content = new MacStackPanel(MacOrientation.Horizontal, spacing: 8f)
                        .AddRange(
                            new MacColorWell(MacSystemColors.SystemBlue.Light) { ShowHexLabel = true },
                            new MacDatePicker(new DateTime(2026, 4, 15), MacDatePickerStyle.TextualStepper))
                });

        // Bottom row: Wave 4 Chart + TableView side-by-side in a 2-column MacGrid
        var bottomGrid = new MacGrid { ColumnSpacing = 12f, RowSpacing = 8f };
        bottomGrid.Columns.Add(MacGridLength.Star(1.2f));
        bottomGrid.Columns.Add(MacGridLength.Star(1f));
        bottomGrid.Rows.Add(MacGridLength.Star(1f));

        MacChart areaChart = CreateChart(MacChartType.Area);
        var table = new MacTableView()
            .AddColumn("Control", "Control", 140f)
            .AddColumn("Wave", "Wave", 80f)
            .AddColumn("Status", "Status", 90f)
            .AddRow(("Control", "MacDataGrid"), ("Wave", "Wave 4"), ("Status", "Pass"))
            .AddRow(("Control", "MacChart"), ("Wave", "Wave 4"), ("Status", "Pass"))
            .AddRow(("Control", "MacCalendar"), ("Wave", "Wave 3"), ("Status", "Pass"))
            .AddRow(("Control", "MacTextArea"), ("Wave", "Wave 2"), ("Status", "Pass"));

        bottomGrid.Add(areaChart, 0, 0);
        bottomGrid.Add(table, 0, 1);

        var mainGrid = new MacGrid { RowSpacing = 12f };
        mainGrid.Columns.Add(MacGridLength.Star(1f));
        mainGrid.Rows.Add(MacGridLength.Auto);
        mainGrid.Rows.Add(MacGridLength.Pixels(115f));
        mainGrid.Rows.Add(MacGridLength.Star(1f));
        mainGrid.Padding = new MacThickness(14f);

        mainGrid.Add(new MacCard("Controls & Indicators", "Waves 0 – 3") { Content = controlsStrip }, 0, 0);
        mainGrid.Add(metricsStrip, 1, 0);
        mainGrid.Add(bottomGrid, 2, 0);

        root.Content = mainGrid;
        return root;
    }
}
