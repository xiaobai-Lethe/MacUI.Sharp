using System.Globalization;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 9: Enterprise Virtualized Data featuring a live 10,000-row virtualized <see cref="MacDataGrid"/>
/// (left-frozen ID &amp; Service columns, Star-weighted responsive columns, interactive checkbox column,
/// sortable headers, quick column filter, live search, inline editable columns, TSV clipboard export, and
/// pinned summary row), <see cref="MacTreeView"/> with tri-state cascading checkboxes, <see cref="MacTreeSelect"/>,
/// <see cref="MacTreeDataGrid"/>, Finder-style <see cref="MacTableView"/>, a live 1,000,000-row O(1)
/// <see cref="MacVirtualListView"/>, and a responsive 24-card <see cref="MacCollectionView"/> gallery.
/// </summary>
public static class DataGridPage
{
    private const int VirtualRowCount = 10_000;
    private const int MillionRowCount = 1_000_000;
    private const int GalleryCardCount = 24;

    private sealed class GalleryCardItem
    {
        public GalleryCardItem(string title, string subtitle)
        {
            Title = title;
            Subtitle = subtitle;
        }

        public string Title { get; }
        public string Subtitle { get; }
    }

    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("表格与树列表", "Tables & Trees"),
            DemoStrings.T(
                "演示万行冻结列与星号列宽数据表格、百万行大列表快速跳转、三态勾选树、大纲表格与响应式卡片画廊。",
                "Explore a 10,000-row data table with frozen & Star columns, a 1,000,000-row list, tri-state trees, outline grids, and a responsive collection gallery.")));

        // --- 1. Live 10,000-Row Virtualized MacDataGrid ---
        var gridCardBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        var gridToolbar = new MacGrid { ColumnSpacing = 8f };
        gridToolbar.Columns.Add(MacGridLength.Star(1f));
        gridToolbar.Columns.Add(MacGridLength.Auto);
        gridToolbar.Columns.Add(MacGridLength.Auto);
        gridToolbar.Columns.Add(MacGridLength.Auto);
        gridToolbar.Rows.Add(MacGridLength.Auto);

        var filterSearch = new MacSearchField(
            DemoStrings.T(
                "搜索 10,000 条服务记录（服务、负责人、地区、状态）...",
                "Search 10,000 service rows (service, owner, region, status)..."))
        {
            Size = ControlSize.Small,
            Tooltip = DemoStrings.T(
                "按服务名称、负责人、部署区域或状态实时筛选 10,000 行数据",
                "Filter all 10,000 rows in real time by service, owner, region, or status")
        };

        var quickFilterBtn = new MacPushButton(
            DemoStrings.T("仅看降级", "Degraded"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Filter,
            Tooltip = DemoStrings.T(
                "一键按「状态」列快速筛选降级服务，再次点击清除列筛选",
                "Quick-filter the Status column to degraded services; click again to clear")
        };

        var copyTsvBtn = new MacPushButton(
            DemoStrings.T("复制 TSV", "Copy TSV"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.ClipboardCopy,
            Tooltip = DemoStrings.T(
                "将当前选中行连同表头复制为制表符分隔的 TSV 文本",
                "Copy selected rows with headers as tab-separated values (TSV)"),
            TooltipShortcut = "Ctrl+C"
        };

        var rowCountBadge = new MacTag(
            DemoStrings.F("{0:N0} 行 · 流畅滚动", "{0:N0} rows · smooth scroll", VirtualRowCount),
            MacTagColor.Blue,
            icon: MacIconGlyph.Layers)
        {
            Tooltip = DemoStrings.T(
                "当前数据视图中的可见行数（支持左侧冻结列与星号自适应列宽）",
                "Visible rows in the active view (with frozen left columns & Star-weighted sizing)")
        };

        gridToolbar.Add(filterSearch, 0, 0);
        gridToolbar.Add(quickFilterBtn, 0, 1);
        gridToolbar.Add(copyTsvBtn, 0, 2);
        gridToolbar.Add(rowCountBadge, 0, 3);

        var dataGrid = new MacDataGrid
        {
            Height = 350f,
            ShowSummaryRow = true,
            AlternatingRows = true,
            ShowGridLines = true
        };

        string colHeaderId = "#";
        string colHeaderService = DemoStrings.T("云端服务", "Cloud Service");
        string colHeaderActive = DemoStrings.T("启用", "Active");
        string colHeaderOwner = DemoStrings.T("负责人（可编辑）", "Owner (Editable)");
        string colHeaderRegion = DemoStrings.T("部署区域", "Region");
        string colHeaderLatency = DemoStrings.T("P99 延迟 (ms)", "P99 (ms)");
        string colHeaderCost = DemoStrings.T("月度成本", "Monthly Cost");
        string colHeaderStatus = DemoStrings.T("状态（可编辑）", "Status (Editable)");

        dataGrid.AddColumn(new MacDataGridColumn("Id", colHeaderId, 64f, MacTextAlignment.End)
        {
            MinWidth = 56f,
            FreezePosition = MacDataGridFreezePosition.Left,
            IsSortable = true,
            SummarySelector = rows => rows.Count.ToString("N0", CultureInfo.InvariantCulture)
        });
        dataGrid.AddColumn(new MacDataGridColumn("Service", colHeaderService, 206f, MacTextAlignment.Start)
        {
            MinWidth = 172f,
            FreezePosition = MacDataGridFreezePosition.Left,
            IsSortable = true,
            SummarySelector = rows => DemoStrings.F("{0:N0} 项服务", "{0:N0} Services", rows.Count)
        });
        dataGrid.AddColumn(new MacDataGridColumn("Active", colHeaderActive, 68f, MacTextAlignment.Center)
        {
            MinWidth = 56f,
            IsSortable = true,
            IsCheckBoxColumn = true,
            CheckStateSelector = item => item is MacDataGridRow row && row["Active"] is bool enabled && enabled,
            CheckStateSetter = (item, enabled) =>
            {
                if (item is MacDataGridRow row)
                    row["Active"] = enabled;
            },
            SummarySelector = rows =>
            {
                if (rows.Count == 0)
                    return "0%";

                int activeCount = 0;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] is MacDataGridRow r && r["Active"] is bool enabled && enabled)
                        activeCount++;
                }

                int pct = (int)Math.Round(activeCount * 100.0 / rows.Count);
                return pct.ToString(CultureInfo.InvariantCulture) + "%";
            }
        });
        dataGrid.AddColumn(new MacDataGridColumn("Owner", colHeaderOwner, 148f, MacTextAlignment.Start)
        {
            WidthMode = MacDataGridColumnWidthMode.Star,
            StarWeight = 1.2f,
            MinWidth = 132f,
            MaxWidth = 320f,
            IsSortable = true,
            IsEditable = true,
            ValueSetter = (item, val) =>
            {
                if (item is MacDataGridRow row)
                    row["Owner"] = val;
            }
        });
        dataGrid.AddColumn(new MacDataGridColumn("Region", colHeaderRegion, 118f, MacTextAlignment.Start)
        {
            WidthMode = MacDataGridColumnWidthMode.Star,
            StarWeight = 0.9f,
            MinWidth = 104f,
            MaxWidth = 240f,
            IsSortable = true
        });
        dataGrid.AddColumn(new MacDataGridColumn("LatencyMs", colHeaderLatency, 102f, MacTextAlignment.End)
        {
            IsSortable = true,
            ValueSelector = item =>
            {
                if (item is MacDataGridRow row && row["LatencyMs"] is double ms)
                    return ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms";
                return string.Empty;
            },
            SummarySelector = rows =>
            {
                if (rows.Count == 0)
                    return DemoStrings.T("均值 0 ms", "Avg 0 ms");

                double sum = 0d;
                int count = 0;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] is MacDataGridRow r && r["LatencyMs"] is double ms)
                    {
                        sum += ms;
                        count++;
                    }
                }
                double avg = count > 0 ? sum / count : 0d;
                return DemoStrings.F("均值 {0:0.1} ms", "Avg {0:0.1} ms", avg);
            }
        });
        dataGrid.AddColumn(new MacDataGridColumn("CostUsd", colHeaderCost, 114f, MacTextAlignment.End)
        {
            IsSortable = true,
            ValueSelector = item =>
            {
                if (item is MacDataGridRow row && row["CostUsd"] is double usd)
                    return "$" + usd.ToString("N2", CultureInfo.InvariantCulture);
                return string.Empty;
            },
            SummarySelector = rows =>
            {
                double total = 0d;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] is MacDataGridRow r && r["CostUsd"] is double usd)
                        total += usd;
                }
                return "$" + total.ToString("N0", CultureInfo.InvariantCulture);
            }
        });

        var statusColumn = new MacDataGridColumn("Status", colHeaderStatus, 112f, MacTextAlignment.Center)
        {
            IsSortable = true,
            IsEditable = true,
            ValueSetter = (item, val) =>
            {
                if (item is MacDataGridRow row)
                    row["Status"] = val;
            }
        };
        dataGrid.AddColumn(statusColumn);

        dataGrid.SetItems(GenerateTelemetryRows(VirtualRowCount));
        dataGrid.Selection.Select(0);

        var gridStatus = new MacLabel(
            DemoStrings.T(
                "左侧「# / 云端服务」列已冻结 · 「负责人 / 地区」按星号比例自适应 · 单击复选框切换启用状态 · 双击编辑或一键复制 TSV。",
                "Left # & Service columns are frozen · Owner & Region use Star sizing · Click checkboxes to toggle · Double-click to edit or copy TSV."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void RefreshRowCountBadge()
        {
            bool filtered = dataGrid.ViewItems.Count != VirtualRowCount;
            rowCountBadge.Text = filtered
                ? DemoStrings.F("匹配 {0:N0} / {1:N0} 行", "{0:N0} of {1:N0} rows", dataGrid.ViewItems.Count, VirtualRowCount)
                : DemoStrings.F("{0:N0} 行 · 流畅滚动", "{0:N0} rows · smooth scroll", VirtualRowCount);
        }

        filterSearch.TextChanged += query =>
        {
            dataGrid.SetFilter(query);
            RefreshRowCountBadge();
        };

        bool quickFilterActive = false;
        string degradedToken = DemoStrings.T("降级", "Degraded");
        quickFilterBtn.Clicked += () =>
        {
            quickFilterActive = !quickFilterActive;
            if (quickFilterActive)
            {
                dataGrid.SetColumnFilter(statusColumn, degradedToken);
                quickFilterBtn.Text = DemoStrings.T("清除筛选", "Clear Filter");
                quickFilterBtn.Icon = MacIconGlyph.FilterX;
                quickFilterBtn.Variant = MacButtonVariant.Primary;
                gridStatus.Text = DemoStrings.F(
                    "已启用快速列筛选：状态 = 「{0}」，共匹配 {1:N0} 行。",
                    "Quick column filter active: Status = \"{0}\" ({1:N0} matching rows).",
                    degradedToken,
                    dataGrid.ViewItems.Count);
            }
            else
            {
                dataGrid.ClearColumnFilters();
                quickFilterBtn.Text = DemoStrings.T("仅看降级", "Degraded");
                quickFilterBtn.Icon = MacIconGlyph.Filter;
                quickFilterBtn.Variant = MacButtonVariant.Secondary;
                gridStatus.Text = DemoStrings.F(
                    "已清除列筛选，恢复显示全部 {0:N0} 行。",
                    "Cleared column filter — showing {0:N0} rows.",
                    dataGrid.ViewItems.Count);
            }

            RefreshRowCountBadge();
        };

        copyTsvBtn.Clicked += () =>
        {
            if (!dataGrid.Selection.HasSelection && dataGrid.ViewItems.Count > 0)
                dataGrid.Selection.Select(0);

            string tsv = dataGrid.CopySelectionAsTsv(includeHeaders: true);
            int selectedRows = dataGrid.Selection.SelectedCount;
            gridStatus.Text = DemoStrings.F(
                "已复制 {0} 行 TSV 数据（含表头，共 {1:N0} 字符）到剪贴板。",
                "Copied {0} row(s) as TSV ({1:N0} chars with headers) to clipboard.",
                selectedRows,
                tsv.Length);
            ctx.ToastManager.Success(DemoStrings.F(
                "已复制 {0} 行 TSV 到剪贴板",
                "Copied {0} row(s) as TSV to clipboard",
                selectedRows));
        };

        string FormatColumnLabel(string key) => key switch
        {
            "Id" => DemoStrings.T("编号", "Id"),
            "Service" => colHeaderService,
            "Active" => colHeaderActive,
            "Owner" => DemoStrings.T("负责人", "Owner"),
            "Region" => colHeaderRegion,
            "LatencyMs" => colHeaderLatency,
            "CostUsd" => colHeaderCost,
            "Status" => DemoStrings.T("状态", "Status"),
            _ => key
        };

        string FormatSortDirection(MacSortDirection dir) => dir switch
        {
            MacSortDirection.Ascending => DemoStrings.T("升序", "Ascending"),
            MacSortDirection.Descending => DemoStrings.T("降序", "Descending"),
            _ => DemoStrings.T("默认", "None")
        };

        dataGrid.SortChanged += (colKey, dir) =>
            gridStatus.Text = DemoStrings.F(
                "已按「{0}」（{1}）排序，共 {2:N0} 行。",
                "Sorted by {0} ({1}) across {2:N0} rows.",
                FormatColumnLabel(colKey),
                FormatSortDirection(dir),
                dataGrid.ViewItems.Count);
        dataGrid.CellEdited += (rowIdx, colKey, newVal) =>
        {
            string colName = FormatColumnLabel(colKey);
            string displayVal = string.Equals(colKey, "Active", StringComparison.Ordinal)
                ? (string.Equals(newVal, bool.TrueString, StringComparison.OrdinalIgnoreCase)
                    ? DemoStrings.T("已启用", "Enabled")
                    : DemoStrings.T("已停用", "Disabled"))
                : newVal;

            gridStatus.Text = DemoStrings.F(
                "已更新第 #{0} 行「{1}」= \"{2}\"。",
                "Updated row #{0} [{1}] = \"{2}\".",
                rowIdx + 1,
                colName,
                displayVal);
            ctx.ToastManager.Success(DemoStrings.F("已更新「{0}」→ {1}", "Updated {0} -> {1}", colName, displayVal));
        };

        gridCardBody.AddRange(gridToolbar, dataGrid, gridStatus);
        page.Add(new MacCard(
            DemoStrings.T("数据表格（MacDataGrid · 10,000 行）", "Data Table (MacDataGrid · 10,000 Rows)"),
            DemoStrings.T("支持左侧冻结列、星号自适应列宽、复选框列、快速列筛选、TSV 导出与底部汇总栏", "Left-frozen columns, Star sizing, checkbox cells, quick column filter, TSV copy & pinned summary row"))
        {
            Content = gridCardBody
        });

        // --- 2. Tri-State Cascading MacTreeView | MacTreeSelect + MacTreeDataGrid ---
        var treeLeftBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        var treeCheckedLabel = new MacLabel(
            DemoStrings.F("已勾选节点：{0}", "Checked nodes: {0}", 4),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        var treeView = new MacTreeView
        {
            Height = 250f,
            ShowCheckBoxes = true,
            CascadeCheckState = true,
            ShowIndentGuides = true,
            EmptyText = DemoStrings.T("暂无目录节点", "No items")
        };

        var rootSrc = new MacTreeNode("src", "MacUI.Sharp", MacIconGlyph.Folder) { IsExpanded = true };
        var grpControls = new MacTreeNode("controls", DemoStrings.T("控件库", "Controls"), MacIconGlyph.Folder) { IsExpanded = true };
        var nodeButtons = new MacTreeNode("buttons", DemoStrings.T("按钮与开关（13 控件）", "Buttons (13 controls)"), MacIconGlyph.Sparkles);
        var nodeData = new MacTreeNode("data", DemoStrings.T("数据表格与虚拟化", "Data & Virtualization"), MacIconGlyph.Layers);
        var nodeCharts = new MacTreeNode("charts", DemoStrings.T("MacChart 原生图表引擎", "MacChart Engine"), MacIconGlyph.Sliders);
        var nodeWorkspace = new MacTreeNode("workspace", DemoStrings.T("Xcode 停靠与 Finder 工作区", "Xcode Dock & Finder"), MacIconGlyph.Folder);
        grpControls.AddChild(nodeButtons);
        grpControls.AddChild(nodeData);
        grpControls.AddChild(nodeCharts);
        grpControls.AddChild(nodeWorkspace);

        var grpHosts = new MacTreeNode("hosts", DemoStrings.T("平台宿主与渲染", "Platform Hosts"), MacIconGlyph.Settings) { IsExpanded = true };
        var nodeWin32 = new MacTreeNode("win32", "MacUI.Sharp.Win32 (ANGLE / WGL)", MacIconGlyph.Shield);
        var nodeLinux = new MacTreeNode("linux", "MacUI.Sharp.Linux (X11 EGL / GLX)", MacIconGlyph.Shield);
        var nodeSkia = new MacTreeNode("skia", DemoStrings.T("MacUI.Sharp.Skia（背景毛玻璃）", "MacUI.Sharp.Skia (Backdrop Blur)"), MacIconGlyph.Sparkles);
        grpHosts.AddChild(nodeWin32);
        grpHosts.AddChild(nodeLinux);
        grpHosts.AddChild(nodeSkia);

        rootSrc.AddChild(grpControls);
        rootSrc.AddChild(grpHosts);
        treeView.AddRoot(rootSrc);

        // Pre-check partial children so parent folders display authentic macOS Indeterminate tri-state!
        treeView.SetChecked(nodeButtons, true);
        treeView.SetChecked(nodeData, true);
        treeView.SetChecked(nodeCharts, true);
        treeView.SetChecked(nodeSkia, true);
        treeView.SelectNode(nodeData);

        void UpdateTreeCheckedSummary()
        {
            IReadOnlyList<MacTreeNode> checkedNodes = treeView.GetCheckedNodes();
            treeCheckedLabel.Text = DemoStrings.F(
                "已勾选 {0} 项（三态级联生效中）",
                "Checked items: {0} (tri-state cascading active)",
                checkedNodes.Count);
        }
        UpdateTreeCheckedSummary();
        treeView.NodeCheckChanged += (_, _) => UpdateTreeCheckedSummary();

        var treeBtnRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        };
        var expAllBtn = new MacPushButton(DemoStrings.T("全部展开", "Expand All"), MacButtonVariant.Secondary, ControlSize.Small);
        expAllBtn.Clicked += () => treeView.ExpandAll();
        var colAllBtn = new MacPushButton(DemoStrings.T("全部折叠", "Collapse All"), MacButtonVariant.Secondary, ControlSize.Small);
        colAllBtn.Clicked += () => treeView.CollapseAll();
        treeBtnRow.AddRange(expAllBtn, colAllBtn, treeCheckedLabel);

        treeLeftBody.AddRange(treeView, treeBtnRow);

        // Right Column: MacTreeSelect + MacTreeDataGrid
        var treeRightBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        var treeSelect = new MacTreeSelect(DemoStrings.T("选择目标组件路径...", "Select target package path..."))
        {
            ShowSearch = true,
            SearchPlaceholder = DemoStrings.T("搜索组件节点...", "Search nodes..."),
            ShowFullPath = true,
            AllowClear = true
        };
        var tsRoot = new MacTreeNode("workspace", DemoStrings.T("示例工程", "Demo Workspace"), MacIconGlyph.Folder) { IsExpanded = true };
        var tsUi = new MacTreeNode("ui", DemoStrings.T("UI 控件模块", "UI Components"), MacIconGlyph.Sparkles) { IsExpanded = true };
        var tsGridLeaf = new MacTreeNode("grid-leaf", "MacDataGrid.cs", MacIconGlyph.Layers);
        var tsChartLeaf = new MacTreeNode("chart-leaf", "MacChart.cs", MacIconGlyph.Sliders);
        tsUi.AddChild(tsGridLeaf);
        tsUi.AddChild(tsChartLeaf);
        var tsTheme = new MacTreeNode("theme", DemoStrings.T("主题配色系统", "Theme System"), MacIconGlyph.Palette) { IsExpanded = true };
        tsTheme.AddChild(new MacTreeNode("oklch-leaf", "OklchColorMath.cs", MacIconGlyph.Palette));
        tsRoot.AddChild(tsUi);
        tsRoot.AddChild(tsTheme);
        treeSelect.AddRoot(tsRoot);
        treeSelect.SelectNode(tsGridLeaf);

        var treeGrid = new MacTreeDataGrid
        {
            Height = 200f,
            ShowIndentGuides = true,
            AlternatingRows = true,
            EmptyText = DemoStrings.T("暂无大纲数据", "No items")
        };
        treeGrid
            .AddColumn(new MacTreeColumn("name", DemoStrings.T("构建目标", "Build Target"), 190f, MacTextAlignment.Start))
            .AddColumn(new MacTreeColumn("kind", DemoStrings.T("类型", "Type"), 96f, MacTextAlignment.Start))
            .AddColumn(new MacTreeColumn("size", DemoStrings.T("体积", "Binary"), 82f, MacTextAlignment.End))
            .AddColumn(new MacTreeColumn("status", DemoStrings.T("健康度", "Health"), 88f, MacTextAlignment.Center));

        var tgCore = new MacTreeNode(
            "tg-core",
            "MacUI.Sharp",
            MacIconGlyph.Folder,
            columnValues: new Dictionary<string, string>
            {
                { "kind", DemoStrings.T("核心库", "Library") },
                { "size", "612 KB" },
                { "status", DemoStrings.T("通过", "Pass") }
            })
        { IsExpanded = true };
        tgCore.AddChild(new MacTreeNode("tg-grid", "MacDataGrid.cs", MacIconGlyph.Layers,
            columnValues: new Dictionary<string, string>
            {
                { "kind", DemoStrings.T("控件", "Control") },
                { "size", "84 KB" },
                { "status", "100%" }
            }));
        tgCore.AddChild(new MacTreeNode("tg-chart", "MacChart.cs", MacIconGlyph.Sliders,
            columnValues: new Dictionary<string, string>
            {
                { "kind", DemoStrings.T("控件", "Control") },
                { "size", "91 KB" },
                { "status", "100%" }
            }));

        var tgSkia = new MacTreeNode(
            "tg-skia",
            "MacUI.Sharp.Skia",
            MacIconGlyph.Sparkles,
            columnValues: new Dictionary<string, string>
            {
                { "kind", DemoStrings.T("渲染器", "Renderer") },
                { "size", "148 KB" },
                { "status", DemoStrings.T("通过", "Pass") }
            })
        { IsExpanded = true };
        tgSkia.AddChild(new MacTreeNode("tg-blur", "SkiaCanvas.cs", MacIconGlyph.Sparkles,
            columnValues: new Dictionary<string, string>
            {
                { "kind", DemoStrings.T("后端", "Backend") },
                { "size", "52 KB" },
                { "status", "2x DPI" }
            }));

        treeGrid.AddRoot(tgCore);
        treeGrid.AddRoot(tgSkia);
        treeGrid.SelectNode(tgCore.Children[0]);

        treeRightBody.AddRange(
            new MacLabel(DemoStrings.T("MacTreeSelect（可搜索树形下拉选择器）", "MacTreeSelect (Searchable Hierarchical Dropdown)"), MacTypographyRole.Caption1) { IsSecondary = true },
            treeSelect,
            new MacLabel(DemoStrings.T("MacTreeDataGrid（多列 Finder 大纲树表格）", "MacTreeDataGrid (Multi-Column Finder Outline View)"), MacTypographyRole.Caption1) { IsSecondary = true },
            treeGrid);

        page.Add(DemoChrome.CreateWeightedTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacTreeView · 三态复选树", "MacTreeView · Tri-State Checkboxes"),
                DemoStrings.T("支持勾选 / 未选 / 半选自动级联的目录树视图", "Cascading Checked / Unchecked / Indeterminate hierarchy"))
            { Content = treeLeftBody },
            new MacCard(
                DemoStrings.T("MacTreeSelect 与 MacTreeDataGrid", "MacTreeSelect & MacTreeDataGrid"),
                DemoStrings.T("支持实时搜索的树形下拉与多列大纲表格", "Searchable tree dropdown & multi-column hierarchical grid"))
            { Content = treeRightBody },
            0.95f,
            1.15f));

        // --- 3. Finder-Style MacTableView | Live 1,000,000-Row O(1) MacVirtualListView ---
        var tableBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        var tableMetaRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacTag(DemoStrings.T("4 个 NuGet 核心包", "4 NuGet Packages"), MacTagColor.Blue, icon: MacIconGlyph.Layers),
            new MacTag(DemoStrings.T("5 TFM · 0 警告", "5 TFMs · 0 Warnings"), MacTagColor.Green, icon: MacIconGlyph.Check));

        var tableView = new MacTableView
        {
            Height = 186f
        };
        tableView
            .AddColumn("pkg", DemoStrings.T("NuGet 包", "NuGet Package"), 142f, MacTextAlignment.Start)
            .AddColumn("role", DemoStrings.T("模块职责", "Role"), 132f, MacTextAlignment.Start)
            .AddColumn("tfms", DemoStrings.T("目标框架", "Targets"), 102f, MacTextAlignment.Center)
            .AddColumn("status", DemoStrings.T("状态", "Status"), 80f, MacTextAlignment.Center)
            .AddRow(
                ("pkg", "MacUI.Sharp"),
                ("role", DemoStrings.T("125 个控件与主题", "125 Controls & Themes")),
                ("tfms", "net48 / 8–11"),
                ("status", DemoStrings.T("5/5 通过", "5/5 Pass")))
            .AddRow(
                ("pkg", "MacUI.Sharp.Skia"),
                ("role", DemoStrings.T("Skia 3 毛玻璃引擎", "Skia 3 Blur Engine")),
                ("tfms", "net48 / 8–11"),
                ("status", DemoStrings.T("5/5 通过", "5/5 Pass")))
            .AddRow(
                ("pkg", "MacUI.Sharp.Win32"),
                ("role", DemoStrings.T("Windows ANGLE/WGL", "Win32 ANGLE / WGL")),
                ("tfms", "net48 / 8–11"),
                ("status", DemoStrings.T("5/5 通过", "5/5 Pass")))
            .AddRow(
                ("pkg", "MacUI.Sharp.Linux"),
                ("role", DemoStrings.T("Linux X11 EGL/GLX", "Linux X11 EGL / GLX")),
                ("tfms", "net48 / 8–11"),
                ("status", DemoStrings.T("5/5 通过", "5/5 Pass")));
        tableView.Selection.Select(0);

        var tableStatus = new MacLabel(
            DemoStrings.T(
                "Finder 风格紧凑表格（28px 行高、无网格线斑马纹、链式 AddRow API · 双击行查看详情）。",
                "Compact Finder-style table (28px row rhythm, borderless stripes, fluent AddRow API · double-click a row)."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        tableView.SelectionChanged += () =>
        {
            int idx = tableView.Selection.PrimaryIndex;
            if (idx >= 0 && idx < tableView.ViewItems.Count && tableView.ViewItems[idx] is MacDataGridRow row)
            {
                string pkg = row["pkg"]?.ToString() ?? string.Empty;
                string role = row["role"]?.ToString() ?? string.Empty;
                tableStatus.Text = DemoStrings.F(
                    "已选中：{0} — {1}（net48、net8.0–net11.0 全部通过）",
                    "Selected: {0} — {1} (net48, net8.0–net11.0 verified)",
                    pkg,
                    role);
            }
        };

        tableView.RowDoubleClicked += (_, item) =>
        {
            if (item is MacDataGridRow row)
            {
                string pkg = row["pkg"]?.ToString() ?? string.Empty;
                ctx.ToastManager.Success(DemoStrings.F(
                    "NuGet 包「{0}」全部 5 个目标框架构建正常！",
                    "NuGet package {0}: all 5 target frameworks verified!",
                    pkg));
            }
        };

        tableBody.AddRange(tableMetaRow, tableView, tableStatus);

        // Right Card: 1,000,000-Row O(1) MacVirtualListView
        var virtualBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        string[] virtualKinds =
        {
            DemoStrings.T("运行日志", "Activity Log"),
            DemoStrings.T("界面缓存", "UI Cache"),
            DemoStrings.T("字体资源", "Font Asset"),
            DemoStrings.T("云端同步", "Cloud Sync"),
            DemoStrings.T("状态更新", "Status Update")
        };
        string[] virtualZones =
        {
            DemoStrings.T("库比蒂诺", "Cupertino"),
            DemoStrings.T("东京", "Tokyo"),
            DemoStrings.T("苏黎世", "Zurich"),
            DemoStrings.T("都柏林", "Dublin")
        };

        var virtualList = new MacVirtualListView
        {
            Height = 186f,
            ItemHeight = 32f,
            AlternatingRows = true,
            ItemCount = MillionRowCount,
            EmptyText = DemoStrings.T("暂无列表项", "No items"),
            TextProvider = idx => DemoStrings.F(
                "#{0:N0} · {1}",
                "#{0:N0} · {1}",
                idx,
                virtualKinds[idx % virtualKinds.Length]),
            SubtitleProvider = idx => DemoStrings.F(
                "{0} · {1:0.0} ms",
                "{0} · {1:0.0} ms",
                virtualZones[(idx * 3) % virtualZones.Length],
                0.8 + ((idx * 17) % 92) / 10.0)
        };
        virtualList.Selection.Select(0);

        var virtualStatus = new MacLabel(
            DemoStrings.T(
                "共 1,000,000 行数据 · 点击上方按钮试试瞬间跳转。",
                "1,000,000 rows ready · Click a button above to jump instantly."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        void JumpToVirtualRow(int targetIndex)
        {
            virtualList.Selection.Select(targetIndex);
            virtualList.ScrollToIndex(targetIndex);
            virtualStatus.Text = DemoStrings.F(
                "已跳转到第 #{0:N0} 行（共 1,000,000 行，仅绘制屏幕可见项）",
                "Jumped to row #{0:N0} of 1,000,000 (rendering visible rows only)",
                targetIndex);
            ctx.ToastManager.Show(
                DemoStrings.F("已跳转到第 #{0:N0} 行", "Jumped to row #{0:N0}", targetIndex),
                MacAlertSeverity.Info,
                1.8);
        }

        var jumpTopBtn = new MacPushButton(DemoStrings.T("顶部", "Top"), MacButtonVariant.Secondary, ControlSize.Small);
        jumpTopBtn.Clicked += () => JumpToVirtualRow(0);

        var jumpMidBtn = new MacPushButton("#500,000", MacButtonVariant.Secondary, ControlSize.Small);
        jumpMidBtn.Clicked += () => JumpToVirtualRow(500_000);

        var jumpEndBtn = new MacPushButton("#999,999", MacButtonVariant.Secondary, ControlSize.Small);
        jumpEndBtn.Clicked += () => JumpToVirtualRow(MillionRowCount - 1);

        var virtualToolbar = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            jumpTopBtn,
            jumpMidBtn,
            jumpEndBtn,
            new MacTag(DemoStrings.T("1,000,000 行", "1,000,000 rows"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles));

        virtualList.ItemActivated += idx =>
        {
            ctx.ToastManager.Success(DemoStrings.F(
                "已打开第 #{0:N0} 行记录",
                "Opened item #{0:N0}",
                idx));
        };

        virtualBody.AddRange(virtualToolbar, virtualList, virtualStatus);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("紧凑表格（MacTableView）", "Compact Table (MacTableView)"),
                DemoStrings.T("展示 4 个核心程序包及各 .NET 版本的兼容状态", "4 core packages & .NET compatibility overview"))
            { Content = tableBody },
            new MacCard(
                DemoStrings.T("百万行大列表（MacVirtualListView）", "1,000,000-Row List (MacVirtualListView)"),
                DemoStrings.T("大列表流畅滚动，支持一键瞬时跳转到顶部、中间与末尾", "Smooth scrolling across one million rows with instant Top / #500,000 / #999,999 jump"))
            { Content = virtualBody }));

        // --- 4. Responsive Virtualized MacCollectionView Gallery (24 Sample Cards) ---
        var galleryBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        List<object> galleryItems = GenerateGalleryCards(GalleryCardCount);

        var collectionView = new MacCollectionView
        {
            Height = 236f,
            ItemWidth = 152f,
            ItemHeight = 96f,
            ColumnSpacing = 10f,
            RowSpacing = 10f,
            SelectionMode = MacSelectionMode.Multiple,
            EmptyText = DemoStrings.T("暂无画廊卡片", "No gallery cards"),
            ItemLabelSelector = item => item is GalleryCardItem card ? card.Title : string.Empty,
            ItemSubtitleSelector = item => item is GalleryCardItem card ? card.Subtitle : string.Empty,
            Tooltip = DemoStrings.T(
                "方向键二维导航 · Ctrl/Shift 多选卡片 · 双击或按 Enter 打开项目",
                "Arrow keys for 2D navigation · Ctrl/Shift to multi-select · Double-click or Enter to open")
        };
        collectionView.SetItems(galleryItems);
        collectionView.SelectedIndex = 0;

        var galleryCountTag = new MacTag(
            DemoStrings.F("{0} 张卡片 · 已选 1", "{0} cards · 1 selected", GalleryCardCount),
            MacTagColor.Purple,
            icon: MacIconGlyph.LayoutGrid)
        {
            Tooltip = DemoStrings.T(
                "随容器宽度自动调整列数，仅虚拟化绘制可见区域卡片",
                "Automatically adapts column count to viewport width with O(visible) virtualization")
        };

        var gallerySelectAllBtn = new MacPushButton(
            DemoStrings.T("全选 24 项", "Select All (24)"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.ListChecks,
            Tooltip = DemoStrings.T("以 O(1) 区间选择模式一键选中全部 24 张画廊卡片", "Select all 24 gallery cards in O(1) range mode"),
            TooltipShortcut = "Ctrl+A"
        };
        gallerySelectAllBtn.Clicked += () => collectionView.SelectAll();

        var galleryClearBtn = new MacPushButton(
            DemoStrings.T("清除选择", "Clear"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Close,
            Tooltip = DemoStrings.T("清空当前所有已选中的画廊卡片", "Clear all selected gallery cards")
        };
        galleryClearBtn.Clicked += () => collectionView.ClearSelection();

        var galleryMultiSwitch = new MacSwitch(true, DemoStrings.T("多选模式", "Multi-Select"))
        {
            Tooltip = DemoStrings.T("在单选与 Ctrl/Shift 范围多选模式之间切换", "Toggle between single selection and Ctrl/Shift multi-selection")
        };
        galleryMultiSwitch.SnapAnimation();
        galleryMultiSwitch.Toggled += allowMulti =>
        {
            collectionView.SelectionMode = allowMulti ? MacSelectionMode.Multiple : MacSelectionMode.Single;
            gallerySelectAllBtn.IsEnabled = allowMulti;
        };

        var galleryStatus = new MacLabel(
            DemoStrings.T(
                "当前选中 #1 · 调整窗口宽度观察自适应多列排布，支持方向键二维移动与双击打开。",
                "Selected #1 · Resize the window to watch responsive column reflow; supports 2D arrow navigation & double-click."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        collectionView.SelectedIndicesChanged += indices =>
        {
            int count = indices.Count;
            galleryCountTag.Text = DemoStrings.F(
                "{0} 张卡片 · 已选 {1}",
                "{0} cards · {1} selected",
                GalleryCardCount,
                count);

            if (count == 0)
            {
                galleryStatus.Text = DemoStrings.T("当前未选中任何卡片。", "No gallery cards selected.");
            }
            else if (count == 1 && collectionView.SelectedIndex >= 0 && collectionView.SelectedIndex < galleryItems.Count &&
                     galleryItems[collectionView.SelectedIndex] is GalleryCardItem activeCard)
            {
                galleryStatus.Text = DemoStrings.F(
                    "已选中 #{0}：{1}（{2}）",
                    "Selected #{0}: {1} ({2})",
                    collectionView.SelectedIndex + 1,
                    activeCard.Title,
                    activeCard.Subtitle);
            }
            else
            {
                galleryStatus.Text = DemoStrings.F(
                    "已多选 {0} / {1} 张卡片（支持 Shift 连续选区与 Ctrl 逐项勾选）。",
                    "Selected {0} of {1} cards (Shift range & Ctrl toggle active).",
                    count,
                    GalleryCardCount);
            }
        };

        collectionView.ItemActivated += (idx, item) =>
        {
            string title = item is GalleryCardItem card
                ? card.Title
                : "#" + (idx + 1).ToString(CultureInfo.InvariantCulture);
            ctx.ToastManager.Success(DemoStrings.F(
                "已打开画廊卡片 #{0}：{1}",
                "Opened gallery card #{0}: {1}",
                idx + 1,
                title));
        };

        var galleryToolbar = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f)
            .AddRange(gallerySelectAllBtn, galleryClearBtn, galleryMultiSwitch, galleryCountTag);

        galleryBody.AddRange(galleryToolbar, collectionView, galleryStatus);

        page.Add(new MacCard(
            DemoStrings.T("响应式卡片画廊（MacCollectionView · 24 张样本）", "Responsive Gallery (MacCollectionView · 24 Sample Cards)"),
            DemoStrings.T("支持自适应多列排布、虚拟化滚动、二维键盘导航与多选标记", "Auto-reflow multi-column layout, virtualized scrolling, 2D keyboard navigation & multi-select badges"))
        {
            Content = galleryBody
        });

        return page;
    }

    private static List<object> GenerateGalleryCards(int count)
    {
        (string TitleZh, string TitleEn, string SubZh, string SubEn)[] catalog =
        {
            ("液态玻璃材质", "Liquid Glass", "毛玻璃折射 · 20px", "Backdrop blur · 20px"),
            ("Skia 渲染API", "Skia Render API", "GPU / 软件双后端", "GPU & Software"),
            ("OKLCH 配色板", "OKLCH Palette", "感知均匀色阶", "Perceptual tones"),
            ("HiDPI 字体清晰", "HiDPI ClearType", "亚像素抗锯齿", "Crisp subpixel text"),
            ("Win32 原生宿主", "Win32 Native Host", "ANGLE / WGL 加速", "ANGLE / WGL accel"),
            ("Wayland 合成器", "Native Wayland", "xdg-shell / HiDPI", "xdg-shell · HiDPI"),
            ("X11 桌面后端", "Linux X11 Host", "EGL / GLX 双通道", "EGL / GLX backend"),
            ("矢量图标套件", "SF Icon Glyphs", "150+ 矢量符号", "150+ vector glyphs"),
            ("弹簧动画物理", "Spring Physics", "自然阻尼曲线", "Damped harmonic"),
            ("SVG 矢量画布", "SVG Vector View", "无损 Retina 缩放", "Crisp Retina vector"),
            ("无障碍语义树", "Accessibility Tree", "UIA / AT-SPI2", "Win32 UIA · AT-SPI2"),
            ("神奇最小化效果", "Genie Minimize", "双三次网格形变", "Bicubic mesh warp")
        };

        var items = new List<object>(count);
        for (int i = 0; i < count; i++)
        {
            (string titleZh, string titleEn, string subZh, string subEn) = catalog[i % catalog.Length];
            int edition = (i / catalog.Length) + 1;
            string title = edition == 1
                ? DemoStrings.T(titleZh, titleEn)
                : DemoStrings.F("{0} · 预设 {1}", "{0} · Preset {1}", DemoStrings.T(titleZh, titleEn), edition);
            string subtitle = DemoStrings.T(subZh, subEn);
            items.Add(new GalleryCardItem(title, subtitle));
        }

        return items;
    }

    private static List<object> GenerateTelemetryRows(int count)
    {
        string[] services =
        {
            DemoStrings.T("图形渲染缓存", "Graphics Render Cache"),
            DemoStrings.T("iCloud 同步网关", "iCloud Sync Gateway"),
            DemoStrings.T("液态玻璃合成服务", "Liquid Glass Service"),
            DemoStrings.T("快捷搜索索引", "Search Index Engine"),
            DemoStrings.T("隔空投送发现服务", "AirDrop Discovery"),
            DemoStrings.T("画面帧率调度", "Frame Pacer"),
            DemoStrings.T("钥匙串安全代理", "Keychain Broker"),
            DemoStrings.T("内容分发网络", "Artifact CDN"),
            DemoStrings.T("字体渲染服务", "Font Service"),
            DemoStrings.T("屏幕刷新同步", "Display Sync Service")
        };
        string[] owners =
        {
            "A. Federighi", "M. Anderson", "J. Ternus", "A. Dye",
            "E. Cue", "J. Srouji", "K. Lynch", "S. Chasen"
        };
        string[] regions =
        {
            DemoStrings.T("库比蒂诺", "us-cupertino"),
            DemoStrings.T("俄勒冈", "us-west-2"),
            DemoStrings.T("苏黎世", "eu-zurich"),
            DemoStrings.T("东京", "ap-tokyo"),
            DemoStrings.T("都柏林", "eu-dublin"),
            DemoStrings.T("弗吉尼亚", "us-east-1")
        };
        string[] statuses =
        {
            DemoStrings.T("健康", "Healthy"),
            DemoStrings.T("健康", "Healthy"),
            DemoStrings.T("健康", "Healthy"),
            DemoStrings.T("极佳", "Optimal"),
            DemoStrings.T("降级", "Degraded"),
            DemoStrings.T("发布中", "Deploying")
        };

        var rows = new List<object>(count);
        for (int i = 0; i < count; i++)
        {
            int id = i + 1;
            string service = string.Format(
                CultureInfo.InvariantCulture,
                "{0} #{1:000}",
                services[i % services.Length],
                (i / services.Length) + 1);
            string owner = owners[(i * 3 + 1) % owners.Length];
            string region = regions[(i * 5 + 2) % regions.Length];
            double latency = 1.4 + ((i * 37) % 185) / 10.0;
            double cost = 48.0 + ((i * 73) % 640) * 1.25;
            string status = statuses[(i * 7) % statuses.Length];

            rows.Add(new MacDataGridRow(
                ("Id", id),
                ("Service", service),
                ("Active", (i % 4) != 3),
                ("Owner", owner),
                ("Region", region),
                ("LatencyMs", latency),
                ("CostUsd", cost),
                ("Status", status)));
        }

        return rows;
    }
}
