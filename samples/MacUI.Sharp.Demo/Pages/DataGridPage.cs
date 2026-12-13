using System.Globalization;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 9: Enterprise Virtualized Data featuring a live 10,000-row virtualized <see cref="MacDataGrid"/>
/// (sortable columns, live search filter, inline editable columns, pinned summary row),
/// <see cref="MacTreeView"/> with tri-state cascading checkboxes, <see cref="MacTreeSelect"/>,
/// <see cref="MacTreeDataGrid"/>, Finder-style <see cref="MacTableView"/>, and a live 1,000,000-row
/// O(1) <see cref="MacVirtualListView"/>.
/// </summary>
public static class DataGridPage
{
    private const int VirtualRowCount = 10_000;
    private const int MillionRowCount = 1_000_000;

    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();
        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("虚拟表格、百万列表与树视图", "Enterprise Virtualized Data"),
            DemoStrings.T(
                "万行 O(visible) 虚拟化 MacDataGrid（排序、搜索筛选、行内编辑与固定汇总行），搭配三态级联 MacTreeView、MacTreeSelect、MacTreeDataGrid，以及 Finder 风格 MacTableView 与百万行 O(1) MacVirtualListView。",
                "10,000-row O(visible) virtualized MacDataGrid with sorting, search filtering, inline editing, and pinned summaries — paired with tri-state MacTreeView, MacTreeSelect, MacTreeDataGrid, Finder-style MacTableView, and a 1,000,000-row O(1) MacVirtualListView.")));

        // --- 1. Live 10,000-Row Virtualized MacDataGrid ---
        var gridCardBody = new MacStackPanel(MacOrientation.Vertical, 10f);

        var gridToolbar = new MacGrid { ColumnSpacing = 10f };
        gridToolbar.Columns.Add(MacGridLength.Star(1f));
        gridToolbar.Columns.Add(MacGridLength.Auto);
        gridToolbar.Columns.Add(MacGridLength.Auto);
        gridToolbar.Rows.Add(MacGridLength.Auto);

        var filterSearch = new MacSearchField(
            DemoStrings.T(
                "筛选 10,000 条云端遥测记录（服务、负责人、区域、状态）...",
                "Filter 10,000 cloud telemetry rows (service, owner, region, status)..."))
        {
            Size = ControlSize.Small
        };
        var rowCountBadge = new MacTag(
            DemoStrings.F("{0:N0} 行 · O(1) 虚拟化", "{0:N0} rows · O(1) virtualized", VirtualRowCount),
            MacTagColor.Blue,
            icon: MacIconGlyph.Layers);
        var editHint = new MacLabel(
            DemoStrings.T("双击「负责人」或「状态」单元格可直接在行内编辑", "Double-click Owner or Status to edit inline"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        gridToolbar.Add(filterSearch, 0, 0);
        gridToolbar.Add(rowCountBadge, 0, 1);
        gridToolbar.Add(editHint, 0, 2);

        var dataGrid = new MacDataGrid
        {
            Height = 350f,
            ShowSummaryRow = true,
            AlternatingRows = true,
            ShowGridLines = true
        };

        string colHeaderId = "#";
        string colHeaderService = DemoStrings.T("云端服务", "Cloud Service");
        string colHeaderOwner = DemoStrings.T("负责人（可编辑）", "Owner (Editable)");
        string colHeaderRegion = DemoStrings.T("部署区域", "Region");
        string colHeaderLatency = DemoStrings.T("P99 延迟 (ms)", "P99 (ms)");
        string colHeaderCost = DemoStrings.T("月度成本", "Monthly Cost");
        string colHeaderStatus = DemoStrings.T("状态（可编辑）", "Status (Editable)");

        dataGrid.AddColumn(new MacDataGridColumn("Id", colHeaderId, 76f, MacTextAlignment.End)
        {
            IsSortable = true,
            SummarySelector = rows => rows.Count.ToString("N0", CultureInfo.InvariantCulture)
        });
        dataGrid.AddColumn(new MacDataGridColumn("Service", colHeaderService, 236f, MacTextAlignment.Start)
        {
            IsSortable = true,
            SummarySelector = rows => DemoStrings.F("{0:N0} 项活跃服务", "{0:N0} Active Services", rows.Count)
        });
        dataGrid.AddColumn(new MacDataGridColumn("Owner", colHeaderOwner, 152f, MacTextAlignment.Start)
        {
            IsSortable = true,
            IsEditable = true,
            ValueSetter = (item, val) =>
            {
                if (item is MacDataGridRow row)
                    row["Owner"] = val;
            }
        });
        dataGrid.AddColumn(new MacDataGridColumn("Region", colHeaderRegion, 128f, MacTextAlignment.Start)
        {
            IsSortable = true
        });
        dataGrid.AddColumn(new MacDataGridColumn("LatencyMs", colHeaderLatency, 108f, MacTextAlignment.End)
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
        dataGrid.AddColumn(new MacDataGridColumn("CostUsd", colHeaderCost, 132f, MacTextAlignment.End)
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
        dataGrid.AddColumn(new MacDataGridColumn("Status", colHeaderStatus, 124f, MacTextAlignment.Center)
        {
            IsSortable = true,
            IsEditable = true,
            ValueSetter = (item, val) =>
            {
                if (item is MacDataGridRow row)
                    row["Status"] = val;
            }
        });

        dataGrid.SetItems(GenerateTelemetryRows(VirtualRowCount));
        dataGrid.Selection.Select(0);

        filterSearch.TextChanged += query =>
        {
            dataGrid.SetFilter(query);
            rowCountBadge.Text = DemoStrings.F(
                "匹配 {0:N0} / {1:N0} 行",
                "{0:N0} of {1:N0} rows",
                dataGrid.ViewItems.Count,
                VirtualRowCount);
        };

        var gridStatus = new MacLabel(
            DemoStrings.T(
                "点击任意列头即可排序 · 拖动列分隔线调整列宽 · 流畅滚动 10,000 行虚拟数据。",
                "Click any column header to sort · Drag column dividers to resize · Scroll 10,000 rows effortlessly."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        string FormatColumnLabel(string key) => key switch
        {
            "Id" => DemoStrings.T("编号", "Id"),
            "Service" => colHeaderService,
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
            gridStatus.Text = DemoStrings.F(
                "已提交第 #{0} 行「{1}」的行内修改 = \"{2}\"。",
                "Committed inline edit on row #{0} [{1}] = \"{2}\".",
                rowIdx + 1,
                colName,
                newVal);
            ctx.ToastManager.Success(DemoStrings.F("已更新「{0}」→ \"{1}\"", "Updated {0} -> \"{1}\"", colName, newVal));
        };

        gridCardBody.AddRange(gridToolbar, dataGrid, gridStatus);
        page.Add(new MacCard(
            DemoStrings.T("MacDataGrid · 万行虚拟化数据表格", "MacDataGrid · 10,000-Row Virtualized Table"),
            DemoStrings.T("可排序列头、实时筛选、行内单元格编辑与底部固定汇总栏", "Sortable headers, live filter, inline editable cells & pinned aggregation summary bar"))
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
        var tsRoot = new MacTreeNode("workspace", DemoStrings.T("工作台工程", "Studio Workspace"), MacIconGlyph.Folder) { IsExpanded = true };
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
                ("role", DemoStrings.T("117 控件与液态玻璃", "117 Controls & Theme")),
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
            DemoStrings.T("遥测事件", "Telemetry Event"),
            DemoStrings.T("着色器缓存", "Shader Cache"),
            DemoStrings.T("字形图集", "Glyph Atlas"),
            DemoStrings.T("同步快照", "Sync Snapshot"),
            DemoStrings.T("渲染通道", "Render Pass")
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
                "当前共 1,000,000 行虚拟记录 · 点击上方按钮体验 O(1) 瞬时行定位。",
                "1,000,000 virtualized rows active · Click Jump buttons above to verify O(1) instant seeking."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        void JumpToVirtualRow(int targetIndex)
        {
            virtualList.Selection.Select(targetIndex);
            virtualList.ScrollToIndex(targetIndex);
            virtualStatus.Text = DemoStrings.F(
                "已 O(1) 瞬时跳转至 #{0:N0}（共 1,000,000 行，仅渲染当前可见视口）",
                "O(1) instant jump to #{0:N0} of 1,000,000 (rendering visible viewport only)",
                targetIndex);
            ctx.ToastManager.Show(
                DemoStrings.F("百万行虚拟列表已定位至 #{0:N0}", "Virtual list jumped to #{0:N0}", targetIndex),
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
            new MacTag(DemoStrings.T("1,000,000 行 · O(1)", "1,000,000 rows · O(1)"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles));

        virtualList.ItemActivated += idx =>
        {
            ctx.ToastManager.Success(DemoStrings.F(
                "已激活百万行虚拟列表记录 #{0:N0}",
                "Activated virtual list item #{0:N0}",
                idx));
        };

        virtualBody.AddRange(virtualToolbar, virtualList, virtualStatus);

        page.Add(DemoChrome.CreateTwoColumnGrid(
            new MacCard(
                DemoStrings.T("MacTableView · Finder 紧凑表格", "MacTableView · Finder Compact Table"),
                DemoStrings.T("4 个 MacUI.Sharp NuGet 包与 5-TFM (net48 / net8–11) 构建矩阵", "4 MacUI.Sharp NuGet packages & 5-TFM (net48 / net8–11) status matrix"))
            { Content = tableBody },
            new MacCard(
                DemoStrings.T("MacVirtualListView · 百万行虚拟列表", "MacVirtualListView · 1,000,000-Row List"),
                DemoStrings.T("O(1) 固定行高视口虚拟化，支持顶部 / #500,000 / #999,999 毫秒瞬时跳转", "O(1) fixed-height virtualization with instant Top / #500,000 / #999,999 jump"))
            { Content = virtualBody }));

        return page;
    }

    private static List<object> GenerateTelemetryRows(int count)
    {
        string[] services =
        {
            DemoStrings.T("Apple Silicon 着色器缓存", "Apple Silicon Shader Cache"),
            DemoStrings.T("iCloud 同步网关", "iCloud Sync Gateway"),
            DemoStrings.T("液态玻璃合成器", "Liquid Glass Compositor"),
            DemoStrings.T("聚光灯索引引擎", "Spotlight Index Engine"),
            DemoStrings.T("隔空投送节点发现", "AirDrop Peer Discovery"),
            DemoStrings.T("Metal 帧率调度器", "Metal Frame Pacer"),
            DemoStrings.T("钥匙串安全代理", "Keychain Enclave Broker"),
            DemoStrings.T("TestFlight 分发 CDN", "TestFlight Artifact CDN"),
            DemoStrings.T("SF 字形图集工作器", "SF Glyph Atlas Worker"),
            DemoStrings.T("ProMotion 垂直同步服务", "ProMotion VSync Daemon")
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
                ("Owner", owner),
                ("Region", region),
                ("LatencyMs", latency),
                ("CostUsd", cost),
                ("Status", status)));
        }

        return rows;
    }
}
