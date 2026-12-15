using System.Globalization;
using System.Reflection;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V08;

/// <summary>
/// Comprehensive 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 verification suite for
/// <c>V0.8-RC4</c> (<c>0.8.0-rc.4</c>) Full Accessibility &amp; Series 0.8 Freeze:
/// <list type="bullet">
/// <item><description>All-controls reflection gate verifying every public concrete <see cref="MacElement"/> control in <c>MacUI.Sharp.Controls</c> reports a non-<see cref="MacAccessibilityRole.Custom"/> semantic role and non-empty <see cref="MacElement.GetAccessibilityName"/></description></item>
/// <item><description>Virtual child <see cref="MacAccessibilityNode"/> generation across all 12 composite controls (<see cref="MacDataGrid"/>, <see cref="MacTreeView"/>, <see cref="MacTreeDataGrid"/>, <see cref="MacListView"/>, <see cref="MacVirtualListView"/>, <see cref="MacCollectionView"/>, <see cref="MacTabView"/>, <see cref="MacTabStrip"/>, <see cref="MacSegmentedControl"/>, <see cref="MacMenuBar"/>, <see cref="MacContextMenu"/>, <see cref="MacSidebar"/>)</description></item>
/// <item><description><see cref="IMacAccessibilityPatternProvider"/> actions (<see cref="IMacAccessibilityPatternProvider.TrySelectItem"/>, <see cref="IMacAccessibilityPatternProvider.TryExpandCollapse"/>, <see cref="IMacAccessibilityPatternProvider.TryScroll"/>, <see cref="IMacAccessibilityPatternProvider.TryGetGridCell"/>, <see cref="IMacAccessibilityPatternProvider.TryGetTextRange"/>) and <see cref="IMacAccessibilityPatternProvider.AccessibilityEventRaised"/></description></item>
/// <item><description><see cref="Win32AccessibilityProvider"/> 39-role UIA mapping, deep patterns (<see cref="ISelectionProvider"/>, <see cref="ISelectionItemProvider"/>, <see cref="IExpandCollapseProvider"/>, <see cref="IScrollProvider"/>, <see cref="IGridProvider"/>, <see cref="IGridItemProvider"/>, <see cref="ITextProvider"/>), <c>AutomationId</c>, <c>LiveSetting</c>, and snapshot cache reuse/invalidation</description></item>
/// <item><description><see cref="LinuxAccessibilityBridge"/> 39-role AT-SPI2 mapping, <see cref="AtSpiAccessibleNode"/> interfaces/states/table metadata/automation IDs, offline signal ring buffer, and safe bus-absent degradation</description></item>
/// <item><description>Series 0.8 integrated freeze smoke combining custom OKLCH theme, <see cref="MacStyleSheet"/>, <see cref="MacTooltipService"/>, <see cref="MacTabStrip"/>, <see cref="MacDateTimePicker"/>, <see cref="MacWebView"/>, <see cref="MacDataGrid"/>, <see cref="MacCollectionView"/>, <see cref="MacChart"/>, and cross-platform accessibility projection</description></item>
/// </list>
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V08RC4AccessibilityAndSeries08FreezeTests : IDisposable
{
    public V08RC4AccessibilityAndSeries08FreezeTests()
    {
        ResetGlobalState();
    }

    public void Dispose()
    {
        ResetGlobalState();
    }

    private static void ResetGlobalState()
    {
        MacWindowManager.CloseAll();
        MacWindowManager.UnbindHost();
        MacWindowManager.ShutdownMode = MacShutdownMode.OnLastWindowClose;
        MacWindowManager.MainWindow = null;
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
    }

    private static MacWindowRoot HostInWindow(
        MacElement content,
        float width = 720f,
        float height = 420f,
        MacTheme? theme = null,
        string title = "Accessibility Test Window")
    {
        var root = new MacWindowRoot(theme ?? MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Clipboard = new InMemoryClipboard(),
            Content = content
        };
        root.TitleBar.Title = title;
        root.Measure(new MacSize(width, height));
        root.Arrange(new MacRect(0f, 0f, width, height));
        return root;
    }

    private static MacAccessibilityNode? FindNodeByRuntimeId(MacAccessibilityNode? current, int runtimeId)
    {
        if (current == null)
            return null;

        if (current.RuntimeId == runtimeId)
            return current;

        for (int i = 0; i < current.Children.Count; i++)
        {
            MacAccessibilityNode? found = FindNodeByRuntimeId(current.Children[i], runtimeId);
            if (found != null)
                return found;
        }

        return null;
    }

    private static AtSpiAccessibleNode? FindAtSpiNodeByRuntimeId(AtSpiAccessibleNode? current, int runtimeId)
    {
        if (current == null)
            return null;

        if (current.RuntimeId == runtimeId)
            return current;

        for (int i = 0; i < current.Children.Count; i++)
        {
            AtSpiAccessibleNode? found = FindAtSpiNodeByRuntimeId(current.Children[i], runtimeId);
            if (found != null)
                return found;
        }

        return null;
    }

    private static IRawElementProviderFragment? FindUiaFragmentByRuntimeId(
        IRawElementProviderFragment? root,
        int targetRuntimeId)
    {
        if (root == null)
            return null;

        int[]? ids = root.GetRuntimeId();
        if (ids != null && ids.Length >= 2 && ids[1] == targetRuntimeId)
            return root;

        IRawElementProviderFragment? child = root.Navigate(UiaNavigateDirection.FirstChild);
        while (child != null)
        {
            IRawElementProviderFragment? match = FindUiaFragmentByRuntimeId(child, targetRuntimeId);
            if (match != null)
                return match;

            child = child.Navigate(UiaNavigateDirection.NextSibling);
        }

        return null;
    }

    private static void AssertCanvasCoordinatesFinite(RecordingCanvas canvas)
    {
        for (int i = 0; i < canvas.Records.Count; i++)
        {
            MacRect b = canvas.Records[i].Bounds;
            Assert.False(float.IsNaN(b.X) || float.IsInfinity(b.X), "Non-finite X in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Y) || float.IsInfinity(b.Y), "Non-finite Y in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Width) || float.IsInfinity(b.Width), "Non-finite Width in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Height) || float.IsInfinity(b.Height), "Non-finite Height in " + canvas.Records[i].Command);
        }
    }

    private static MacElement InstantiateControlForGate(
        Type controlType,
        IReadOnlyDictionary<Type, Func<MacElement>> factories)
    {
        if (factories.TryGetValue(controlType, out Func<MacElement>? factory))
            return factory();

        ConstructorInfo? defaultCtor = controlType.GetConstructor(
            BindingFlags.Public | BindingFlags.Instance,
            binder: null,
            types: Type.EmptyTypes,
            modifiers: null);
        if (defaultCtor != null)
            return (MacElement)defaultCtor.Invoke(Array.Empty<object>());

        ConstructorInfo[] ctors = controlType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        for (int i = 0; i < ctors.Length; i++)
        {
            ParameterInfo[] parameters = ctors[i].GetParameters();
            bool allOptionalOrParams = true;
            for (int p = 0; p < parameters.Length; p++)
            {
                bool isParamArray = parameters[p].IsDefined(typeof(ParamArrayAttribute), inherit: false);
                if (!parameters[p].HasDefaultValue && !isParamArray)
                {
                    allOptionalOrParams = false;
                    break;
                }
            }

            if (!allOptionalOrParams)
                continue;

            object?[] args = new object?[parameters.Length];
            for (int p = 0; p < parameters.Length; p++)
            {
                if (parameters[p].IsDefined(typeof(ParamArrayAttribute), inherit: false))
                {
                    Type elemType = parameters[p].ParameterType.GetElementType() ?? typeof(object);
                    args[p] = Array.CreateInstance(elemType, 0);
                }
                else
                {
                    object? rawDefault = parameters[p].DefaultValue;
                    if (parameters[p].ParameterType == typeof(IntPtr))
                        args[p] = IntPtr.Zero;
                    else if (parameters[p].ParameterType == typeof(UIntPtr))
                        args[p] = UIntPtr.Zero;
                    else
                        args[p] = rawDefault == DBNull.Value ? null : rawDefault;
                }
            }

            return (MacElement)ctors[i].Invoke(args);
        }

        throw new InvalidOperationException(
            "Unable to instantiate control type " + controlType.FullName + " in the Series 0.8 accessibility gate.");
    }

    // =========================================================================
    // 1. All-Controls Semantic Accessibility Gate (2 tests)
    // =========================================================================

    [Fact]
    public void AllControls_ReflectionGate_EveryPublicConcreteControlHasSemanticRoleAndAccessibleName()
    {
        var factories = new Dictionary<Type, Func<MacElement>>
        {
            [typeof(MacBadge)] = () => new MacBadge("New"),
            [typeof(MacCheckBox)] = () => new MacCheckBox("Enable Auto-Save"),
            [typeof(MacCollectionView)] = () => new MacCollectionView { Name = "Asset Gallery" },
            [typeof(MacFormField)] = () => new MacFormField("Email", new MacTextField("you@example.com")),
            [typeof(MacHyperlinkButton)] = () => new MacHyperlinkButton("Open Docs", "https://example.com"),
            [typeof(MacImage)] = () => new MacImage(MacImageSource.FromBgraPixels(2, 2, new byte[16], "PreviewImage")),
            [typeof(MacLabel)] = () => new MacLabel("Status Label"),
            [typeof(MacProgressBar)] = () => new MacProgressBar(50d, 100d) { Name = "Upload Progress" },
            [typeof(MacPushButton)] = () => new MacPushButton("Apply"),
            [typeof(MacRadioButton)] = () => new MacRadioButton("Choice A", "SampleGroup"),
            [typeof(MacRichTextBlock)] = () => new MacRichTextBlock(new MacFormattedText().Append("Formatted Summary")),
            [typeof(MacSearchField)] = () => new MacSearchField("Search Workspace"),
            [typeof(MacSegmentedControl)] = () => new MacSegmentedControl("Overview", "Details"),
            [typeof(MacSheet)] = () => new MacSheet("Preferences"),
            [typeof(MacSlider)] = () => new MacSlider(0d, 100d, 50d) { Name = "Master Volume" },
            [typeof(MacSvgIcon)] = () => new MacSvgIcon("search"),
            [typeof(MacSwitch)] = () => new MacSwitch(true, "Sync Cloud"),
            [typeof(MacTextArea)] = () => new MacTextArea("Release Notes"),
            [typeof(MacTextField)] = () => new MacTextField("Project Name")
        };

        Type[] allExported = typeof(MacElement).Assembly.GetExportedTypes();
        var controlTypes = new List<Type>(140);
        for (int i = 0; i < allExported.Length; i++)
        {
            Type t = allExported[i];
            if (!t.IsClass || t.IsAbstract || t.IsGenericTypeDefinition)
                continue;
            if (!typeof(MacElement).IsAssignableFrom(t))
                continue;

            string ns = t.Namespace ?? string.Empty;
            if (!string.Equals(ns, "MacUI.Sharp.Controls", StringComparison.Ordinal) &&
                !ns.StartsWith("MacUI.Sharp.Controls.", StringComparison.Ordinal))
            {
                continue;
            }

            controlTypes.Add(t);
        }

        controlTypes.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));
        Assert.True(controlTypes.Count >= 115, "Expected at least 115 public concrete controls, discovered " + controlTypes.Count);

        var failures = new List<string>();
        for (int i = 0; i < controlTypes.Count; i++)
        {
            Type controlType = controlTypes[i];
            MacElement? instance = null;
            try
            {
                instance = InstantiateControlForGate(controlType, factories);
                MacAccessibilityRole role = instance.GetAccessibilityRole();
                string name = instance.GetAccessibilityName();

                if (role == MacAccessibilityRole.Custom || string.IsNullOrWhiteSpace(name))
                {
                    failures.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}: Role={1}, Name=\"{2}\"",
                        controlType.Name,
                        role,
                        name ?? "<null>"));
                }
            }
            catch (Exception ex)
            {
                failures.Add(controlType.Name + ": Exception during instantiation/inspection: " + ex.Message);
            }
            finally
            {
                if (instance is IDisposable disposable)
                    disposable.Dispose();
            }
        }

        string failureReport = failures.Count > 0
            ? "Semantic accessibility gate failed for " + failures.Count + " control(s):\n" + string.Join("\n", failures)
            : string.Empty;
        Assert.True(string.IsNullOrEmpty(failureReport), failureReport);
    }

    [Fact]
    public void AllControls_AccessibilityMetadataAndStateHooks_FlowIntoAccessibilityNodes()
    {
        var expander = new MacExpander("Advanced Options", new MacLabel("Details"), isExpanded: true)
        {
            AutomationId = "advanced-expander"
        };
        var readOnlyField = new MacTextField("Locked Code")
        {
            Text = "LOCKED-001",
            IsReadOnly = true,
            AutomationId = "locked-code-field"
        };
        var liveBanner = new MacLabel("Build succeeded")
        {
            AutomationId = "build-live-status",
            AccessibilityLiveRegion = "polite"
        };
        var radioSelected = new MacRadioButton("Production", "EnvGroup", isSelected: true)
        {
            AutomationId = "env-prod-radio"
        };
        var popUp = new MacPopUpButton("Select Target")
        {
            AutomationId = "target-popup"
        };
        popUp.AddItem("win", "Windows").AddItem("linux", "Linux");

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(12f) };
        stack.AddChild(expander);
        stack.AddChild(readOnlyField);
        stack.AddChild(liveBanner);
        stack.AddChild(radioSelected);
        stack.AddChild(popUp);

        MacWindowRoot root = HostInWindow(stack, width: 640f, height: 420f);
        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        MacAccessibilityNode? expanderNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(expander));
        Assert.NotNull(expanderNode);
        Assert.Equal("advanced-expander", expanderNode!.AutomationId);
        Assert.Equal(true, expanderNode.IsExpanded);

        MacAccessibilityNode? fieldNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(readOnlyField));
        Assert.NotNull(fieldNode);
        Assert.Equal("locked-code-field", fieldNode!.AutomationId);
        Assert.True(fieldNode.IsReadOnly);
        Assert.Equal("LOCKED-001", fieldNode.Value);

        MacAccessibilityNode? liveNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(liveBanner));
        Assert.NotNull(liveNode);
        Assert.Equal("build-live-status", liveNode!.AutomationId);
        Assert.Equal("polite", liveNode.LiveRegionPoliteness);

        MacAccessibilityNode? radioNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(radioSelected));
        Assert.NotNull(radioNode);
        Assert.True(radioNode!.IsSelected);
        Assert.Equal(true, radioNode.IsChecked);

        MacAccessibilityNode? popUpNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(popUp));
        Assert.NotNull(popUpNode);
        Assert.Equal(MacAccessibilityRole.ComboBox, popUpNode!.Role);
        Assert.Equal(false, popUpNode.IsExpanded);
    }

    // =========================================================================
    // 2. Virtual Child Accessibility Nodes (12 composite controls) (4 tests)
    // =========================================================================

    [Fact]
    public void VirtualChildren_DataGridTreeViewAndTreeDataGrid_EmitHeadersRowsExpandAndSelectionStates()
    {
        var dataGrid = new MacDataGrid { Height = 130f };
        dataGrid.AddColumn(new MacDataGridColumn("Name", "Name", 140f))
                .AddColumn(new MacDataGridColumn("Role", "Role", 140f));
        dataGrid.AddItem(new MacDataGridRow(("Name", "Alice"), ("Role", "Engineer")));
        dataGrid.AddItem(new MacDataGridRow(("Name", "Bob"), ("Role", "Designer")));
        dataGrid.AddItem(new MacDataGridRow(("Name", "Carol"), ("Role", "PM")));
        dataGrid.Selection.Select(1);

        var treeView = new MacTreeView { Height = 120f };
        var expandedFolder = new MacTreeNode("folder-src", "src") { IsExpanded = true };
        var selectedLeaf = new MacTreeNode("file-app", "App.cs");
        expandedFolder.AddChild(selectedLeaf);
        expandedFolder.AddChild(new MacTreeNode("file-main", "Program.cs"));
        var collapsedFolder = new MacTreeNode("folder-tests", "tests") { IsExpanded = false };
        collapsedFolder.AddChild(new MacTreeNode("file-test", "UnitTests.cs"));
        treeView.AddRoot(expandedFolder).AddRoot(collapsedFolder);
        treeView.SelectedNode = selectedLeaf;

        var treeDataGrid = new MacTreeDataGrid { Height = 130f };
        treeDataGrid.AddColumn(new MacTreeColumn("Name", "Item", 160f))
                    .AddColumn(new MacTreeColumn("Size", "Size", 100f));
        var tdgRoot = new MacTreeNode(
            "tdg-root",
            "Assets",
            columnValues: new Dictionary<string, string> { ["Size"] = "12 MB" })
        {
            IsExpanded = true
        };
        var tdgChild = new MacTreeNode(
            "tdg-icon",
            "icon.png",
            columnValues: new Dictionary<string, string> { ["Size"] = "48 KB" });
        tdgRoot.AddChild(tdgChild);
        treeDataGrid.AddRoot(tdgRoot);
        treeDataGrid.SelectedNode = tdgChild;

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(8f) };
        stack.AddChild(dataGrid);
        stack.AddChild(treeView);
        stack.AddChild(treeDataGrid);

        MacWindowRoot root = HostInWindow(stack, width: 700f, height: 480f);
        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        // 1. MacDataGrid virtual header + rows
        MacAccessibilityNode? dgNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(dataGrid));
        Assert.NotNull(dgNode);
        Assert.Equal(MacAccessibilityRole.DataGrid, dgNode!.Role);
        Assert.Equal(3, dgNode.RowCount);
        Assert.Equal(2, dgNode.ColumnCount);
        Assert.NotEmpty(dgNode.Children);

        MacAccessibilityNode headerNode = Assert.Single(dgNode.Children, c => c.Role == MacAccessibilityRole.Header);
        Assert.Equal(2, headerNode.Children.Count);
        Assert.Equal(MacAccessibilityRole.HeaderItem, headerNode.Children[0].Role);
        Assert.Equal("Name", headerNode.Children[0].Name);
        Assert.Equal("Role", headerNode.Children[1].Name);

        var rowNodes = new List<MacAccessibilityNode>();
        for (int i = 0; i < dgNode.Children.Count; i++)
        {
            if (dgNode.Children[i].Role == MacAccessibilityRole.DataItem)
                rowNodes.Add(dgNode.Children[i]);
        }

        Assert.Equal(3, rowNodes.Count);
        Assert.False(rowNodes[0].IsSelected);
        Assert.True(rowNodes[1].IsSelected);
        Assert.Contains("Bob", rowNodes[1].Name, StringComparison.Ordinal);
        Assert.Equal(1, rowNodes[1].RowIndex);

        // 2. MacTreeView virtual TreeItems with expand/collapse + selection
        MacAccessibilityNode? tvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(treeView));
        Assert.NotNull(tvNode);
        Assert.Equal(MacAccessibilityRole.Tree, tvNode!.Role);
        Assert.Equal(4, tvNode.Children.Count); // src, App.cs, Program.cs, tests
        Assert.All(tvNode.Children, child =>
        {
            Assert.Equal(MacAccessibilityRole.TreeItem, child.Role);
            Assert.False(string.IsNullOrWhiteSpace(child.Name));
        });
        Assert.Equal(true, tvNode.Children[0].IsExpanded);
        Assert.Equal("src", tvNode.Children[0].Name);
        Assert.True(tvNode.Children[1].IsSelected);
        Assert.Equal("App.cs", tvNode.Children[1].Name);
        Assert.Null(tvNode.Children[1].IsExpanded);
        Assert.Equal(false, tvNode.Children[3].IsExpanded);
        Assert.Equal("tests", tvNode.Children[3].Name);

        // 3. MacTreeDataGrid virtual header + TreeItems
        MacAccessibilityNode? tdgNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(treeDataGrid));
        Assert.NotNull(tdgNode);
        Assert.Equal(MacAccessibilityRole.Tree, tdgNode!.Role);
        Assert.Equal(2, tdgNode.RowCount);
        Assert.Equal(2, tdgNode.ColumnCount);

        MacAccessibilityNode tdgHeader = Assert.Single(tdgNode.Children, c => c.Role == MacAccessibilityRole.Header);
        Assert.Equal(2, tdgHeader.Children.Count);
        Assert.Equal("Item", tdgHeader.Children[0].Name);

        var tdgItems = new List<MacAccessibilityNode>();
        for (int i = 0; i < tdgNode.Children.Count; i++)
        {
            if (tdgNode.Children[i].Role == MacAccessibilityRole.TreeItem)
                tdgItems.Add(tdgNode.Children[i]);
        }

        Assert.Equal(2, tdgItems.Count);
        Assert.Equal("Assets", tdgItems[0].Name);
        Assert.Equal(true, tdgItems[0].IsExpanded);
        Assert.Equal("icon.png", tdgItems[1].Name);
        Assert.True(tdgItems[1].IsSelected);
    }

    [Fact]
    public void VirtualChildren_ListViewVirtualListViewAndCollectionView_EmitBoundedItemNodesWithSelection()
    {
        var listView = new MacListView { Height = 120f };
        listView.AddItem(new MacListItem("l1", "Inbox", "12 unread"))
                .AddItem(new MacListItem("l2", "Sent", "Up to date"))
                .AddItem(new MacListItem("l3", "Archive"));
        listView.SelectedIndex = 1;

        var virtualList = new MacVirtualListView
        {
            Height = 130f,
            ItemCount = 200,
            TextProvider = idx => "Log Entry #" + (idx + 1).ToString(CultureInfo.InvariantCulture)
        };
        virtualList.Selection.Select(2);

        var collectionItems = new List<object>(120);
        for (int i = 0; i < 120; i++)
            collectionItems.Add("Card " + (i + 1).ToString(CultureInfo.InvariantCulture));

        var collectionView = new MacCollectionView
        {
            Height = 150f,
            ItemWidth = 100f,
            ItemHeight = 60f,
            ItemsSource = collectionItems,
            ItemLabelSelector = obj => obj?.ToString() ?? string.Empty
        };
        collectionView.SelectedIndex = 3;

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(8f) };
        stack.AddChild(listView);
        stack.AddChild(virtualList);
        stack.AddChild(collectionView);

        MacWindowRoot root = HostInWindow(stack, width: 700f, height: 500f);
        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        // 1. MacListView
        MacAccessibilityNode? lvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(listView));
        Assert.NotNull(lvNode);
        Assert.Equal(MacAccessibilityRole.List, lvNode!.Role);
        Assert.Equal(3, lvNode.Children.Count);
        Assert.Equal(MacAccessibilityRole.ListItem, lvNode.Children[1].Role);
        Assert.Equal("Sent", lvNode.Children[1].Name);
        Assert.True(lvNode.Children[1].IsSelected);
        Assert.False(lvNode.Children[0].IsSelected);

        // 2. MacVirtualListView (bounded to MaxVirtualItemsPerControl ListItems alongside ScrollBar)
        MacAccessibilityNode? vlvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(virtualList));
        Assert.NotNull(vlvNode);
        Assert.Equal(MacAccessibilityRole.List, vlvNode!.Role);
        var vlvItems = new List<MacAccessibilityNode>();
        for (int i = 0; i < vlvNode.Children.Count; i++)
        {
            if (vlvNode.Children[i].Role == MacAccessibilityRole.ListItem)
                vlvItems.Add(vlvNode.Children[i]);
        }
        Assert.NotEmpty(vlvItems);
        Assert.True(vlvItems.Count <= MacAccessibilityTreeBuilder.MaxVirtualItemsPerControl);
        Assert.Equal("Log Entry #1", vlvItems[0].Name);
        Assert.Equal("Log Entry #3", vlvItems[2].Name);
        Assert.True(vlvItems[2].IsSelected);

        // 3. MacCollectionView (bounded to MaxVirtualItemsPerControl ListItems + 2D RowIndex/ColumnIndex)
        MacAccessibilityNode? cvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(collectionView));
        Assert.NotNull(cvNode);
        Assert.Equal(MacAccessibilityRole.List, cvNode!.Role);
        var cvItems = new List<MacAccessibilityNode>();
        for (int i = 0; i < cvNode.Children.Count; i++)
        {
            if (cvNode.Children[i].Role == MacAccessibilityRole.ListItem)
                cvItems.Add(cvNode.Children[i]);
        }
        Assert.NotEmpty(cvItems);
        Assert.True(cvItems.Count <= MacAccessibilityTreeBuilder.MaxVirtualItemsPerControl);
        Assert.Equal(MacAccessibilityRole.ListItem, cvItems[3].Role);
        Assert.Equal("Card 4", cvItems[3].Name);
        Assert.True(cvItems[3].IsSelected);
        Assert.True(cvItems[3].RowIndex >= 0);
        Assert.True(cvItems[3].ColumnIndex >= 0);
    }

    [Fact]
    public void VirtualChildren_TabViewTabStripAndSegmentedControl_EmitTabAndSegmentChildNodes()
    {
        var tabView = new MacTabView { Height = 120f };
        tabView.AddTab("t-gen", "General", new MacLabel("General Content"))
               .AddTab("t-sec", "Security", new MacLabel("Security Content"))
               .AddTab("t-adv", "Advanced", new MacLabel("Advanced Content"));
        tabView.SelectTab(1);

        var tabStrip = new MacTabStrip { Height = 38f };
        tabStrip.AddTab(new MacTabStripItem("Overview") { Tooltip = "Workspace overview" })
                .AddTab(new MacTabStripItem("Terminal") { BadgeText = "2" })
                .AddTab(new MacTabStripItem("Output"));
        tabStrip.SelectedIndex = 2;

        var segmented = new MacSegmentedControl("Day", "Week", "Month") { Height = 30f };
        segmented.Select(1);

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 12f, Padding = new MacThickness(12f) };
        stack.AddChild(tabView);
        stack.AddChild(tabStrip);
        stack.AddChild(segmented);

        MacWindowRoot root = HostInWindow(stack, width: 700f, height: 420f);
        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        // 1. MacTabView
        MacAccessibilityNode? tvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(tabView));
        Assert.NotNull(tvNode);
        Assert.Equal(MacAccessibilityRole.Tab, tvNode!.Role);
        var tabViewItems = new List<MacAccessibilityNode>();
        for (int i = 0; i < tvNode.Children.Count; i++)
        {
            if (tvNode.Children[i].Role == MacAccessibilityRole.TabItem)
                tabViewItems.Add(tvNode.Children[i]);
        }

        Assert.Equal(3, tabViewItems.Count);
        Assert.Equal("General", tabViewItems[0].Name);
        Assert.Equal("Security", tabViewItems[1].Name);
        Assert.True(tabViewItems[1].IsSelected);
        Assert.False(tabViewItems[0].IsSelected);

        // 2. MacTabStrip
        MacAccessibilityNode? tsNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(tabStrip));
        Assert.NotNull(tsNode);
        Assert.Equal(MacAccessibilityRole.Tab, tsNode!.Role);
        Assert.Equal(3, tsNode.Children.Count);
        Assert.Equal(MacAccessibilityRole.TabItem, tsNode.Children[0].Role);
        Assert.Equal("Overview", tsNode.Children[0].Name);
        Assert.Equal("Workspace overview", tsNode.Children[0].HelpText);
        Assert.Equal("2", tsNode.Children[1].Value);
        Assert.Equal("Output", tsNode.Children[2].Name);
        Assert.True(tsNode.Children[2].IsSelected);

        // 3. Standalone MacSegmentedControl
        MacAccessibilityNode? segNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(segmented));
        Assert.NotNull(segNode);
        Assert.Equal(3, segNode!.Children.Count);
        Assert.All(segNode.Children, c => Assert.Equal(MacAccessibilityRole.Button, c.Role));
        Assert.Equal("Day", segNode.Children[0].Name);
        Assert.Equal("Week", segNode.Children[1].Name);
        Assert.True(segNode.Children[1].IsSelected);
        Assert.Equal("Month", segNode.Children[2].Name);
    }

    [Fact]
    public void VirtualChildren_MenuBarContextMenuAndSidebar_EmitMenuAndNavigationChildNodes()
    {
        var menuBar = new MacMenuBar { Height = 30f };
        menuBar.AddMenu("File", new[]
        {
            new MacMenuItem("New File", shortcutText: "Ctrl+N"),
            new MacMenuItem("Save", shortcutText: "Ctrl+S")
        });
        menuBar.AddMenu("Edit", new[]
        {
            new MacMenuItem("Undo", shortcutText: "Ctrl+Z")
        });

        var sidebar = new MacSidebar { Width = 200f };
        sidebar.AddItem(new MacSidebarItem("nav-home", "Home", MacIconGlyph.Home, Section: "Workspace"))
               .AddItem(new MacSidebarItem("nav-docs", "Documents", MacIconGlyph.Folder, Badge: "5", Section: "Workspace"))
               .AddItem(new MacSidebarItem("nav-settings", "Settings", MacIconGlyph.Settings, Section: "System"));
        sidebar.Select("nav-docs");

        var contentStack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f };
        contentStack.AddChild(menuBar);
        contentStack.AddChild(new MacLabel("Workspace Area"));

        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Clipboard = new InMemoryClipboard(),
            Sidebar = sidebar,
            Content = contentStack
        };
        root.TitleBar.Title = "Navigation Shell";
        root.Measure(new MacSize(760f, 440f));
        root.Arrange(new MacRect(0f, 0f, 760f, 440f));

        // Open a MacContextMenu in root.PopupLayer
        var contextMenu = new MacContextMenu();
        contextMenu.AddItem(new MacMenuItem("Copy", shortcutText: "Ctrl+C"));
        contextMenu.AddSeparator();
        contextMenu.AddItem(new MacMenuItem("Word Wrap", isChecked: true));
        contextMenu.Show(root.PopupLayer, new MacPoint(260f, 96f));
        root.Measure(new MacSize(760f, 440f));
        root.Arrange(new MacRect(0f, 0f, 760f, 440f));

        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        // 1. MacMenuBar
        MacAccessibilityNode? mbNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(menuBar));
        Assert.NotNull(mbNode);
        Assert.Equal(MacAccessibilityRole.MenuBar, mbNode!.Role);
        Assert.Equal(2, mbNode.Children.Count);
        Assert.Equal(MacAccessibilityRole.MenuItem, mbNode.Children[0].Role);
        Assert.Equal("File", mbNode.Children[0].Name);
        Assert.Equal(false, mbNode.Children[0].IsExpanded);
        Assert.Equal("Edit", mbNode.Children[1].Name);

        // 2. MacContextMenu
        MacAccessibilityNode? cmNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(contextMenu));
        Assert.NotNull(cmNode);
        Assert.Equal(MacAccessibilityRole.Menu, cmNode!.Role);
        Assert.Equal(3, cmNode.Children.Count);
        Assert.Equal(MacAccessibilityRole.MenuItem, cmNode.Children[0].Role);
        Assert.Equal("Copy", cmNode.Children[0].Name);
        Assert.Equal("Ctrl+C", cmNode.Children[0].Value);
        Assert.Equal(MacAccessibilityRole.Separator, cmNode.Children[1].Role);
        Assert.Equal(MacAccessibilityRole.MenuItem, cmNode.Children[2].Role);
        Assert.Equal("Word Wrap", cmNode.Children[2].Name);
        Assert.Equal(true, cmNode.Children[2].IsChecked);

        // 3. MacSidebar
        MacAccessibilityNode? sbNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(sidebar));
        Assert.NotNull(sbNode);
        Assert.Equal(MacAccessibilityRole.List, sbNode!.Role);
        Assert.Equal(3, sbNode.Children.Count);
        Assert.All(sbNode.Children, item => Assert.Equal(MacAccessibilityRole.ListItem, item.Role));
        Assert.Equal("Home", sbNode.Children[0].Name);
        Assert.Equal("Documents", sbNode.Children[1].Name);
        Assert.True(sbNode.Children[1].IsSelected);
        Assert.Equal("Settings", sbNode.Children[2].Name);
    }

    // =========================================================================
    // 3. IMacAccessibilityPatternProvider Actions & Live Events (3 tests)
    // =========================================================================

    [Fact]
    public void PatternProvider_TrySelectItemAndTryExpandCollapse_DriveVirtualItemsAndExpandableControls()
    {
        var listView = new MacListView { Height = 100f };
        listView.AddItem(new MacListItem("i0", "First"))
                .AddItem(new MacListItem("i1", "Second"));
        listView.SelectedIndex = 0;

        var tabStrip = new MacTabStrip { Height = 36f };
        tabStrip.AddTab(new MacTabStripItem("Code"))
                .AddTab(new MacTabStripItem("Design"));
        tabStrip.SelectedIndex = 0;

        var expander = new MacExpander("Diagnostics", new MacLabel("Metrics"), isExpanded: false);
        var popUp = new MacPopUpButton("Channel");
        popUp.AddItem("stable", "Stable").AddItem("beta", "Beta");

        var treeView = new MacTreeView { Height = 110f };
        var parentNode = new MacTreeNode("p1", "Workspace") { IsExpanded = false };
        parentNode.AddChild(new MacTreeNode("c1", "README.md"));
        treeView.AddRoot(parentNode);

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(10f) };
        stack.AddChild(listView);
        stack.AddChild(tabStrip);
        stack.AddChild(expander);
        stack.AddChild(popUp);
        stack.AddChild(treeView);

        MacWindowRoot root = HostInWindow(stack, width: 680f, height: 460f);
        var builder = new MacAccessibilityTreeBuilder(root);
        IMacAccessibilityPatternProvider patterns = builder;
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        // TrySelectItem on virtual MacListView item 1
        MacAccessibilityNode? lvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(listView));
        Assert.NotNull(lvNode);
        Assert.True(patterns.TrySelectItem(lvNode!.Children[1].RuntimeId));
        Assert.Equal(1, listView.SelectedIndex);

        // TrySelectItem on virtual MacTabStrip item 1
        MacAccessibilityNode? tsNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(tabStrip));
        Assert.NotNull(tsNode);
        Assert.True(patterns.TrySelectItem(tsNode!.Children[1].RuntimeId));
        Assert.Equal(1, tabStrip.SelectedIndex);

        // TryExpandCollapse on MacExpander
        int expanderId = MacAccessibilityTreeBuilder.GetRuntimeId(expander);
        Assert.True(patterns.TryExpandCollapse(expanderId, expand: true));
        Assert.True(expander.IsExpanded);
        Assert.True(patterns.TryExpandCollapse(expanderId, expand: false));
        Assert.False(expander.IsExpanded);

        // TryExpandCollapse on MacPopUpButton
        int popUpId = MacAccessibilityTreeBuilder.GetRuntimeId(popUp);
        Assert.True(patterns.TryExpandCollapse(popUpId, expand: true));
        Assert.True(popUp.IsOpen);
        Assert.True(patterns.TryExpandCollapse(popUpId, expand: false));
        Assert.False(popUp.IsOpen);

        // TryExpandCollapse on virtual MacTreeView parent node
        MacAccessibilityNode? tvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(treeView));
        Assert.NotNull(tvNode);
        int treeParentVirtualId = tvNode!.Children[0].RuntimeId;
        Assert.True(patterns.TryExpandCollapse(treeParentVirtualId, expand: true));
        Assert.True(parentNode.IsExpanded);
        Assert.True(patterns.TryExpandCollapse(treeParentVirtualId, expand: false));
        Assert.False(parentNode.IsExpanded);
    }

    [Fact]
    public void PatternProvider_TryScrollTryGetGridCellAndTryGetTextRange_OperateOnLiveControls()
    {
        var tallContent = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f };
        for (int i = 0; i < 14; i++)
            tallContent.AddChild(new MacLabel("Scrollable Row " + i.ToString(CultureInfo.InvariantCulture)) { Height = 28f });

        var scrollViewer = new MacScrollViewer
        {
            Height = 110f,
            VerticalScrollEnabled = true,
            Content = tallContent
        };

        var grid = new MacDataGrid { Height = 120f };
        grid.AddColumn(new MacDataGridColumn("ColA", "Key", 120f))
            .AddColumn(new MacDataGridColumn("ColB", "Value", 160f));
        grid.AddItem(new MacDataGridRow(("ColA", "Host"), ("ColB", "localhost")));
        grid.AddItem(new MacDataGridRow(("ColA", "Port"), ("ColB", "8080")));

        var textField = new MacTextField("Greeting")
        {
            Text = "Hello MacUI",
            Selection = new MacTextSelection(6, 11)
        };
        var passwordField = new MacTextField("Secret")
        {
            IsPassword = true,
            Text = "s3cr3t"
        };

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(8f) };
        stack.AddChild(scrollViewer);
        stack.AddChild(grid);
        stack.AddChild(textField);
        stack.AddChild(passwordField);

        MacWindowRoot root = HostInWindow(stack, width: 680f, height: 460f);
        var builder = new MacAccessibilityTreeBuilder(root);
        IMacAccessibilityPatternProvider patterns = builder;
        builder.BuildAccessibilityTree();

        // 1. TryScroll on MacScrollViewer
        Assert.True(scrollViewer.MaxScrollOffsetY > 50f);
        int scrollId = MacAccessibilityTreeBuilder.GetRuntimeId(scrollViewer);
        Assert.True(patterns.TryScroll(scrollId, horizontalPercent: null, verticalPercent: 50.0));
        Assert.True(scrollViewer.ScrollOffsetY > 10f);

        MacAccessibilityNode refreshedTree = builder.BuildAccessibilityTree();
        MacAccessibilityNode? scrollNode = FindNodeByRuntimeId(refreshedTree, scrollId);
        Assert.NotNull(scrollNode);
        Assert.True(scrollNode!.IsVerticallyScrollable);
        Assert.NotNull(scrollNode.ScrollPercentY);
        Assert.InRange(scrollNode.ScrollPercentY!.Value, 45.0, 55.0);

        // 2. TryGetGridCell on MacDataGrid
        int gridId = MacAccessibilityTreeBuilder.GetRuntimeId(grid);
        MacAccessibilityNode? cell = patterns.TryGetGridCell(gridId, row: 1, column: 1);
        Assert.NotNull(cell);
        Assert.Equal(MacAccessibilityRole.DataItem, cell!.Role);
        Assert.Equal("8080", cell.Name);
        Assert.Equal("8080", cell.Value);
        Assert.Equal(1, cell.RowIndex);
        Assert.Equal(1, cell.ColumnIndex);
        Assert.Null(patterns.TryGetGridCell(gridId, row: 99, column: 0));

        // 3. TryGetTextRange on MacTextField & password masking
        int textFieldId = MacAccessibilityTreeBuilder.GetRuntimeId(textField);
        Assert.True(patterns.TryGetTextRange(textFieldId, out string text, out int selStart, out int selLen));
        Assert.Equal("Hello MacUI", text);
        Assert.Equal(6, selStart);
        Assert.Equal(5, selLen);

        int pwdId = MacAccessibilityTreeBuilder.GetRuntimeId(passwordField);
        Assert.True(patterns.TryGetTextRange(pwdId, out string masked, out _, out _));
        Assert.Equal(new string('\u2022', 6), masked);
    }

    [Fact]
    public void PatternProvider_AccessibilityEventRaised_EmitsFocusValueSelectionStructureAndLiveRegionEvents()
    {
        var textField = new MacTextField("Project") { Text = "Alpha" };
        var listView = new MacListView { Height = 90f };
        listView.AddItem(new MacListItem("a", "Alpha"))
                .AddItem(new MacListItem("b", "Beta"));
        var liveStatus = new MacLabel("Idle")
        {
            AccessibilityLiveRegion = "polite"
        };

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(10f) };
        stack.AddChild(textField);
        stack.AddChild(listView);
        stack.AddChild(liveStatus);

        MacWindowRoot root = HostInWindow(stack, width: 640f, height: 360f);
        var builder = new MacAccessibilityTreeBuilder(root);
        var received = new List<MacAccessibilityEventArgs>();
        builder.AccessibilityEventRaised += args => received.Add(args);

        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        // 1. FocusChanged via live FocusManager
        Assert.True(builder.FocusAccessibilityNode(MacAccessibilityTreeBuilder.GetRuntimeId(textField)));

        // 2. ValueChanged via action provider
        Assert.True(builder.SetAccessibilityNodeValue(MacAccessibilityTreeBuilder.GetRuntimeId(textField), "Beta"));

        // 3. SelectionChanged via pattern provider on virtual item
        MacAccessibilityNode? lvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(listView));
        Assert.NotNull(lvNode);
        Assert.True(builder.TrySelectItem(lvNode!.Children[1].RuntimeId));

        // 4. StructureChanged
        builder.NotifyStructureChanged(stack);

        // 5. LiveRegionChanged
        builder.NotifyLiveRegionChanged(liveStatus, "Compilation complete");

        Assert.Contains(received, e => e.Kind == MacAccessibilityEventKind.FocusChanged && e.RuntimeId == MacAccessibilityTreeBuilder.GetRuntimeId(textField));
        Assert.Contains(received, e => e.Kind == MacAccessibilityEventKind.ValueChanged && e.NewValue == "Beta");
        Assert.Contains(received, e => e.Kind == MacAccessibilityEventKind.SelectionChanged && e.NewValue == "Beta");
        Assert.Contains(received, e => e.Kind == MacAccessibilityEventKind.StructureChanged && e.RuntimeId == MacAccessibilityTreeBuilder.GetRuntimeId(stack));
        Assert.Contains(received, e => e.Kind == MacAccessibilityEventKind.LiveRegionChanged && e.NewValue == "Compilation complete");
    }

    // =========================================================================
    // 4. Win32 UIA Deep Patterns, Properties & Snapshot Cache (5 tests)
    // =========================================================================

    [Fact]
    public void Win32Uia_MapAccessibilityRoleToUiaControlType_MapsAll39RolesToValidControlTypes()
    {
        Array allRoles = Enum.GetValues(typeof(MacAccessibilityRole));
        Assert.Equal(39, allRoles.Length);

        foreach (object? boxed in allRoles)
        {
            MacAccessibilityRole role = (MacAccessibilityRole)boxed!;
            int controlTypeId = Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(role);
            Assert.True(
                controlTypeId >= 50000 && controlTypeId <= 50040,
                "Role " + role + " mapped to invalid UIA ControlTypeId " + controlTypeId);
        }

        Assert.Equal(Win32AccessibilityProvider.UiaDataGridControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.DataGrid));
        Assert.Equal(Win32AccessibilityProvider.UiaDataItemControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.DataItem));
        Assert.Equal(Win32AccessibilityProvider.UiaHeaderControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Header));
        Assert.Equal(Win32AccessibilityProvider.UiaHeaderItemControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.HeaderItem));
        Assert.Equal(Win32AccessibilityProvider.UiaMenuBarControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.MenuBar));
        Assert.Equal(Win32AccessibilityProvider.UiaStatusBarControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.StatusBar));
        Assert.Equal(Win32AccessibilityProvider.UiaToolTipControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Tooltip));
        Assert.Equal(Win32AccessibilityProvider.UiaSeparatorControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Separator));
        Assert.Equal(Win32AccessibilityProvider.UiaCalendarControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Calendar));
        Assert.Equal(Win32AccessibilityProvider.UiaDocumentControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Document));
        Assert.Equal(Win32AccessibilityProvider.UiaSpinnerControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Spinner));
        Assert.Equal(Win32AccessibilityProvider.UiaTitleBarControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.TitleBar));
        Assert.Equal(Win32AccessibilityProvider.UiaImageControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Chart));
    }

    [Fact]
    public void Win32Uia_SelectionAndGridPatterns_ExposeDataGridSelectionCellsAndMetadata()
    {
        var grid = new MacDataGrid
        {
            Height = 160f,
            AutomationId = "orders-grid"
        };
        grid.AddColumn(new MacDataGridColumn("Sku", "SKU", 110f))
            .AddColumn(new MacDataGridColumn("Price", "Price", 110f));
        grid.AddItem(new MacDataGridRow(("Sku", "A-100"), ("Price", "$19")));
        grid.AddItem(new MacDataGridRow(("Sku", "B-200"), ("Price", "$49")));
        grid.AddItem(new MacDataGridRow(("Sku", "C-300"), ("Price", "$99")));
        grid.Selection.Select(0);

        MacWindowRoot root = HostInWindow(grid, width: 640f, height: 360f);
        var builder = new MacAccessibilityTreeBuilder(root);
        var uia = new Win32AccessibilityProvider(IntPtr.Zero, builder, dpiScale: 1f);
        try
        {
            int gridId = MacAccessibilityTreeBuilder.GetRuntimeId(grid);
            IRawElementProviderFragment? gridFrag = FindUiaFragmentByRuntimeId(uia, gridId);
            Assert.NotNull(gridFrag);

            var gridSimple = (IRawElementProviderSimple)gridFrag!;
            Assert.Equal("orders-grid", gridSimple.GetPropertyValue(Win32AccessibilityProvider.UiaAutomationIdPropertyId));
            Assert.Equal(Win32AccessibilityProvider.UiaDataGridControlTypeId, gridSimple.GetPropertyValue(Win32AccessibilityProvider.UiaControlTypePropertyId));

            // ISelectionProvider (10001)
            var selectionProvider = gridSimple.GetPatternProvider(Win32AccessibilityProvider.UiaSelectionPatternId) as ISelectionProvider;
            Assert.NotNull(selectionProvider);
            IRawElementProviderSimple[] selectedItems = selectionProvider!.GetSelection();
            Assert.Single(selectedItems);

            // ISelectionItemProvider (10010) on third row -> Select() mutates MacDataGrid selection
            MacAccessibilityNode tree = builder.BuildAccessibilityTree();
            MacAccessibilityNode? gridNode = FindNodeByRuntimeId(tree, gridId);
            Assert.NotNull(gridNode);
            MacAccessibilityNode thirdRowNode = Assert.Single(gridNode!.Children, c => c.Role == MacAccessibilityRole.DataItem && c.RowIndex == 2);

            IRawElementProviderFragment? thirdRowFrag = FindUiaFragmentByRuntimeId(uia, thirdRowNode.RuntimeId);
            Assert.NotNull(thirdRowFrag);
            var selectionItem = ((IRawElementProviderSimple)thirdRowFrag!).GetPatternProvider(Win32AccessibilityProvider.UiaSelectionItemPatternId) as ISelectionItemProvider;
            Assert.NotNull(selectionItem);
            Assert.False(selectionItem!.IsSelected);
            selectionItem.Select();
            Assert.True(grid.Selection.IsSelected(2));
            Assert.True(selectionItem.IsSelected);

            // IGridProvider (10006) & IGridItemProvider (10007)
            var gridPattern = gridSimple.GetPatternProvider(Win32AccessibilityProvider.UiaGridPatternId) as IGridProvider;
            Assert.NotNull(gridPattern);
            Assert.Equal(3, gridPattern!.RowCount);
            Assert.Equal(2, gridPattern.ColumnCount);

            IRawElementProviderSimple? cellProvider = gridPattern.GetItem(1, 1);
            Assert.NotNull(cellProvider);
            Assert.Equal("$49", cellProvider!.GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId));

            var gridItemPattern = cellProvider.GetPatternProvider(Win32AccessibilityProvider.UiaGridItemPatternId) as IGridItemProvider;
            Assert.NotNull(gridItemPattern);
            Assert.Equal(1, gridItemPattern!.Row);
            Assert.Equal(1, gridItemPattern.Column);
            Assert.Equal(1, gridItemPattern.RowSpan);
            Assert.Equal(1, gridItemPattern.ColumnSpan);
            Assert.NotNull(gridItemPattern.ContainingGrid);
        }
        finally
        {
            uia.Disconnect();
        }
    }

    [Fact]
    public void Win32Uia_ExpandCollapseAndScrollPatterns_DriveTreeViewComboBoxAndScrollViewer()
    {
        var treeView = new MacTreeView { Height = 100f };
        var folder = new MacTreeNode("f-root", "Modules") { IsExpanded = false };
        folder.AddChild(new MacTreeNode("f-core", "Core"));
        treeView.AddRoot(folder);

        var combo = new MacPopUpButton("Theme");
        combo.AddItem("light", "Light").AddItem("dark", "Dark");

        var tallPanel = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 6f };
        for (int i = 0; i < 15; i++)
            tallPanel.AddChild(new MacLabel("Line " + i.ToString(CultureInfo.InvariantCulture)) { Height = 26f });

        var scrollViewer = new MacScrollViewer
        {
            Height = 110f,
            VerticalScrollEnabled = true,
            Content = tallPanel
        };

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(10f) };
        stack.AddChild(treeView);
        stack.AddChild(combo);
        stack.AddChild(scrollViewer);

        MacWindowRoot root = HostInWindow(stack, width: 680f, height: 420f);
        var builder = new MacAccessibilityTreeBuilder(root);
        var uia = new Win32AccessibilityProvider(IntPtr.Zero, builder, dpiScale: 1f);
        try
        {
            MacAccessibilityNode tree = builder.BuildAccessibilityTree();
            MacAccessibilityNode? tvNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(treeView));
            Assert.NotNull(tvNode);
            int folderVirtualId = tvNode!.Children[0].RuntimeId;

            // 1. IExpandCollapseProvider (10005) on TreeItem
            IRawElementProviderFragment? treeItemFrag = FindUiaFragmentByRuntimeId(uia, folderVirtualId);
            Assert.NotNull(treeItemFrag);
            var treeExpandPattern = ((IRawElementProviderSimple)treeItemFrag!).GetPatternProvider(Win32AccessibilityProvider.UiaExpandCollapsePatternId) as IExpandCollapseProvider;
            Assert.NotNull(treeExpandPattern);
            Assert.Equal(UiaExpandCollapseState.Collapsed, treeExpandPattern!.ExpandCollapseState);
            treeExpandPattern.Expand();
            Assert.True(folder.IsExpanded);
            Assert.Equal(UiaExpandCollapseState.Expanded, treeExpandPattern.ExpandCollapseState);
            treeExpandPattern.Collapse();
            Assert.False(folder.IsExpanded);
            Assert.Equal(UiaExpandCollapseState.Collapsed, treeExpandPattern.ExpandCollapseState);

            // 2. IExpandCollapseProvider (10005) on ComboBox (MacPopUpButton)
            IRawElementProviderFragment? comboFrag = FindUiaFragmentByRuntimeId(uia, MacAccessibilityTreeBuilder.GetRuntimeId(combo));
            Assert.NotNull(comboFrag);
            var comboExpandPattern = ((IRawElementProviderSimple)comboFrag!).GetPatternProvider(Win32AccessibilityProvider.UiaExpandCollapsePatternId) as IExpandCollapseProvider;
            Assert.NotNull(comboExpandPattern);
            comboExpandPattern!.Expand();
            Assert.True(combo.IsOpen);
            Assert.Equal(UiaExpandCollapseState.Expanded, comboExpandPattern.ExpandCollapseState);
            comboExpandPattern.Collapse();
            Assert.False(combo.IsOpen);
            Assert.Equal(UiaExpandCollapseState.Collapsed, comboExpandPattern.ExpandCollapseState);

            // 3. IScrollProvider (10004) on MacScrollViewer
            IRawElementProviderFragment? scrollFrag = FindUiaFragmentByRuntimeId(uia, MacAccessibilityTreeBuilder.GetRuntimeId(scrollViewer));
            Assert.NotNull(scrollFrag);
            var scrollPattern = ((IRawElementProviderSimple)scrollFrag!).GetPatternProvider(Win32AccessibilityProvider.UiaScrollPatternId) as IScrollProvider;
            Assert.NotNull(scrollPattern);
            Assert.True(scrollPattern!.VerticallyScrollable);
            scrollPattern.SetScrollPercent(Win32AccessibilityProvider.UiaScrollPatternNoScroll, 50.0);
            Assert.True(scrollViewer.ScrollOffsetY > 10f);
            Assert.InRange(scrollPattern.VerticalScrollPercent, 45.0, 55.0);
        }
        finally
        {
            uia.Disconnect();
        }
    }

    [Fact]
    public void Win32Uia_TextPatternAutomationIdAndLiveSetting_ExposeTextRangesAndProperties()
    {
        var textField = new MacTextField("Query")
        {
            Text = "MacUI Sharp",
            Selection = new MacTextSelection(0, 5),
            AutomationId = "query-textbox"
        };
        var politeLabel = new MacLabel("Indexing...")
        {
            AutomationId = "status-polite",
            AccessibilityLiveRegion = "polite"
        };
        var assertiveLabel = new MacLabel("Connection lost")
        {
            AutomationId = "status-assertive",
            AccessibilityLiveRegion = "assertive"
        };

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(10f) };
        stack.AddChild(textField);
        stack.AddChild(politeLabel);
        stack.AddChild(assertiveLabel);

        MacWindowRoot root = HostInWindow(stack, width: 640f, height: 340f);
        var builder = new MacAccessibilityTreeBuilder(root);
        var uia = new Win32AccessibilityProvider(IntPtr.Zero, builder, dpiScale: 1f);
        try
        {
            // AutomationId (30011) & LiveSetting (30135)
            IRawElementProviderFragment? tfFrag = FindUiaFragmentByRuntimeId(uia, MacAccessibilityTreeBuilder.GetRuntimeId(textField));
            Assert.NotNull(tfFrag);
            var tfSimple = (IRawElementProviderSimple)tfFrag!;
            Assert.Equal("query-textbox", tfSimple.GetPropertyValue(Win32AccessibilityProvider.UiaAutomationIdPropertyId));
            Assert.Equal((int)UiaLiveSetting.Off, tfSimple.GetPropertyValue(Win32AccessibilityProvider.UiaLiveSettingPropertyId));

            IRawElementProviderFragment? politeFrag = FindUiaFragmentByRuntimeId(uia, MacAccessibilityTreeBuilder.GetRuntimeId(politeLabel));
            Assert.NotNull(politeFrag);
            Assert.Equal("status-polite", ((IRawElementProviderSimple)politeFrag!).GetPropertyValue(Win32AccessibilityProvider.UiaAutomationIdPropertyId));
            Assert.Equal((int)UiaLiveSetting.Polite, ((IRawElementProviderSimple)politeFrag).GetPropertyValue(Win32AccessibilityProvider.UiaLiveSettingPropertyId));

            IRawElementProviderFragment? assertiveFrag = FindUiaFragmentByRuntimeId(uia, MacAccessibilityTreeBuilder.GetRuntimeId(assertiveLabel));
            Assert.NotNull(assertiveFrag);
            Assert.Equal("status-assertive", ((IRawElementProviderSimple)assertiveFrag!).GetPropertyValue(Win32AccessibilityProvider.UiaAutomationIdPropertyId));
            Assert.Equal((int)UiaLiveSetting.Assertive, ((IRawElementProviderSimple)assertiveFrag).GetPropertyValue(Win32AccessibilityProvider.UiaLiveSettingPropertyId));

            // ITextProvider (10014)
            var textProvider = tfSimple.GetPatternProvider(Win32AccessibilityProvider.UiaTextPatternId) as ITextProvider;
            Assert.NotNull(textProvider);
            Assert.Equal("MacUI Sharp", textProvider!.DocumentRange.GetText(-1));

            ITextRangeProvider[] selectionRanges = textProvider.GetSelection();
            Assert.Single(selectionRanges);
            Assert.Equal("MacUI", selectionRanges[0].GetText(-1));

            ITextRangeProvider? foundSharp = textProvider.DocumentRange.FindText("Sharp", backward: false, ignoreCase: false);
            Assert.NotNull(foundSharp);
            Assert.Equal("Sharp", foundSharp!.GetText(-1));
        }
        finally
        {
            uia.Disconnect();
        }
    }

    [Fact]
    public void Win32Uia_SnapshotCacheReuseInvalidationAndEventTracking_WorkDeterministically()
    {
        var button = new MacPushButton("Refresh");
        var status = new MacLabel("Ready") { AccessibilityLiveRegion = "polite" };
        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(10f) };
        stack.AddChild(button);
        stack.AddChild(status);

        MacWindowRoot root = HostInWindow(stack, width: 640f, height: 320f);
        var builder = new MacAccessibilityTreeBuilder(root);
        var uia = new Win32AccessibilityProvider(IntPtr.Zero, builder, dpiScale: 1f)
        {
            SnapshotCacheTtlMs = 5000
        };

        try
        {
            Assert.Equal(0, uia.SnapshotBuildCount);

            // Burst UIA queries within TTL reuse a single built snapshot
            Assert.Equal("Accessibility Test Window", uia.GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId));
            Assert.NotNull(uia.Navigate(UiaNavigateDirection.FirstChild));
            Assert.NotNull(uia.Navigate(UiaNavigateDirection.LastChild));
            Assert.Equal(1, uia.SnapshotBuildCount);

            // Explicit InvalidateSnapshotCache forces a clean rebuild on the next query
            uia.InvalidateSnapshotCache();
            Assert.Equal("Accessibility Test Window", uia.GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId));
            Assert.Equal(2, uia.SnapshotBuildCount);

            // Live events bridged through builder increment RaisedEventCount and invalidate cache
            int eventsBefore = uia.RaisedEventCount;
            builder.NotifyLiveRegionChanged(status, "Updated");
            builder.NotifyStructureChanged(stack);
            Assert.True(uia.RaisedEventCount >= eventsBefore + 2);

            Assert.Equal("Accessibility Test Window", uia.GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId));
            Assert.True(uia.SnapshotBuildCount >= 3);
        }
        finally
        {
            uia.Disconnect();
        }

        Assert.True(uia.IsDisconnected);
        Assert.Null(uia.GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId));
    }

    // =========================================================================
    // 5. Linux AT-SPI2 Bridge & Offline Signal Verification (4 tests)
    // =========================================================================

    [Fact]
    public void LinuxAtSpi_MapRole_MapsAll39RolesToCanonicalAtSpiRoleNames()
    {
        Array allRoles = Enum.GetValues(typeof(MacAccessibilityRole));
        Assert.Equal(39, allRoles.Length);

        foreach (object? boxed in allRoles)
        {
            MacAccessibilityRole role = (MacAccessibilityRole)boxed!;
            string mapped = LinuxAccessibilityBridge.MapRole(role);
            Assert.False(string.IsNullOrWhiteSpace(mapped), "AT-SPI2 role name was empty for " + role);
            Assert.Equal(mapped, LinuxAccessibilityBridge.MapAtSpiRole(role));

            if (role != MacAccessibilityRole.Custom)
                Assert.NotEqual("unknown", mapped);
        }

        Assert.Equal("unknown", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Custom));
        Assert.Equal("table", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.DataGrid));
        Assert.Equal("table cell", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.DataItem));
        Assert.Equal("header", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Header));
        Assert.Equal("table column header", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.HeaderItem));
        Assert.Equal("menu bar", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.MenuBar));
        Assert.Equal("status bar", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.StatusBar));
        Assert.Equal("tool tip", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Tooltip));
        Assert.Equal("separator", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Separator));
        Assert.Equal("calendar", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Calendar));
        Assert.Equal("document frame", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Document));
        Assert.Equal("spin button", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Spinner));
        Assert.Equal("title bar", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.TitleBar));
        Assert.Equal("chart", LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Chart));
    }

    [Fact]
    public void LinuxAtSpi_ProjectedNodes_ExposeSupportedInterfacesStatesTableMetricsAndAutomationId()
    {
        var grid = new MacDataGrid
        {
            Height = 130f,
            AutomationId = "linux-grid"
        };
        grid.AddColumn(new MacDataGridColumn("Key", "Key", 120f))
            .AddColumn(new MacDataGridColumn("Val", "Value", 120f));
        grid.AddItem(new MacDataGridRow(("Key", "Mode"), ("Val", "Wayland")));
        grid.AddItem(new MacDataGridRow(("Key", "DPI"), ("Val", "200%")));
        grid.Selection.Select(0);

        var treeView = new MacTreeView { Height = 100f };
        var expanded = new MacTreeNode("n-exp", "Expanded") { IsExpanded = true };
        expanded.AddChild(new MacTreeNode("n-leaf", "Leaf"));
        var collapsed = new MacTreeNode("n-col", "Collapsed") { IsExpanded = false };
        collapsed.AddChild(new MacTreeNode("n-hidden", "Hidden"));
        treeView.AddRoot(expanded).AddRoot(collapsed);

        var readOnlyField = new MacTextField("ReadOnly")
        {
            Text = "Immutable",
            IsReadOnly = true,
            AutomationId = "linux-readonly",
            AccessibilityLiveRegion = "polite"
        };

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(10f) };
        stack.AddChild(grid);
        stack.AddChild(treeView);
        stack.AddChild(readOnlyField);

        MacWindowRoot root = HostInWindow(stack, width: 680f, height: 420f);
        var builder = new MacAccessibilityTreeBuilder(root);
        using var bridge = new LinuxAccessibilityBridge { Provider = builder };

        AtSpiAccessibleNode? snapshot = bridge.BuildSnapshot();
        Assert.NotNull(snapshot);

        // DataGrid -> table + Table/Selection interfaces + RowCount/ColumnCount + AutomationId
        AtSpiAccessibleNode? gridNode = FindAtSpiNodeByRuntimeId(snapshot, MacAccessibilityTreeBuilder.GetRuntimeId(grid));
        Assert.NotNull(gridNode);
        Assert.Equal("table", gridNode!.AtSpiRole);
        Assert.Equal(2, gridNode.RowCount);
        Assert.Equal(2, gridNode.ColumnCount);
        Assert.Equal("linux-grid", gridNode.AutomationId);
        Assert.Contains(LinuxAccessibilityBridge.AtSpiTableInterface, gridNode.SupportedInterfaces);
        Assert.Contains(LinuxAccessibilityBridge.AtSpiSelectionInterface, gridNode.SupportedInterfaces);

        AtSpiAccessibleNode selectedRow = Assert.Single(gridNode.Children, c => c.SourceRole == MacAccessibilityRole.DataItem && c.IsSelected);
        Assert.Contains("selectable", selectedRow.States);
        Assert.Contains("selected", selectedRow.States);

        // TreeView items -> expandable / expanded / collapsed
        AtSpiAccessibleNode? treeNode = FindAtSpiNodeByRuntimeId(snapshot, MacAccessibilityTreeBuilder.GetRuntimeId(treeView));
        Assert.NotNull(treeNode);
        AtSpiAccessibleNode expandedItem = Assert.Single(treeNode!.Children, c => c.Name == "Expanded");
        Assert.Contains("expandable", expandedItem.States);
        Assert.Contains("expanded", expandedItem.States);

        AtSpiAccessibleNode collapsedItem = Assert.Single(treeNode.Children, c => c.Name == "Collapsed");
        Assert.Contains("expandable", collapsedItem.States);
        Assert.Contains("collapsed", collapsedItem.States);

        // Read-only TextBox -> read-only state, Text interface, no EditableText interface
        AtSpiAccessibleNode? roNode = FindAtSpiNodeByRuntimeId(snapshot, MacAccessibilityTreeBuilder.GetRuntimeId(readOnlyField));
        Assert.NotNull(roNode);
        Assert.Equal("linux-readonly", roNode!.AutomationId);
        Assert.Equal("polite", roNode.LiveRegionPoliteness);
        Assert.Contains("read-only", roNode.States);
        Assert.Contains(LinuxAccessibilityBridge.AtSpiTextInterface, roNode.SupportedInterfaces);
        Assert.DoesNotContain(LinuxAccessibilityBridge.AtSpiEditableTextInterface, roNode.SupportedInterfaces);
    }

    [Fact]
    public void LinuxAtSpi_SignalEmittersAndLiveEventSubscription_RecordSignalsOffline()
    {
        var input = new MacTextField("Command") { Text = "init" };
        var liveLabel = new MacLabel("Ready") { AccessibilityLiveRegion = "assertive" };
        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 8f, Padding = new MacThickness(10f) };
        stack.AddChild(input);
        stack.AddChild(liveLabel);

        MacWindowRoot root = HostInWindow(stack, width: 640f, height: 320f);
        var builder = new MacAccessibilityTreeBuilder(root);
        using var bridge = new LinuxAccessibilityBridge { Provider = builder };

        int inputId = MacAccessibilityTreeBuilder.GetRuntimeId(input);

        // 1. Direct signal emitters populate RecentEmittedSignals deterministically offline
        bridge.EmitFocusEvent(inputId, isFocused: true, nodeName: "Command");
        bridge.EmitStateChangedEvent(inputId, "selected", stateValue: true, payload: "Item 1");
        bridge.EmitPropertyChangedEvent(inputId, "accessible-name", newValue: "Search Command");
        bridge.EmitChildrenChangedEvent(inputId, added: true, childIndex: 0, childRuntimeId: 99, childName: "Child");

        IReadOnlyList<AtSpiSignalRecord> directSignals = bridge.RecentEmittedSignals;
        Assert.Equal(4, directSignals.Count);
        Assert.Equal("StateChanged", directSignals[0].MemberName);
        Assert.Equal("focused", directSignals[0].Detail);
        Assert.Equal(1, directSignals[0].Detail1);
        Assert.Equal("StateChanged", directSignals[1].MemberName);
        Assert.Equal("selected", directSignals[1].Detail);
        Assert.Equal("PropertyChange", directSignals[2].MemberName);
        Assert.Equal("accessible-name", directSignals[2].Detail);
        Assert.Equal("Search Command", directSignals[2].Payload);
        Assert.Equal("ChildrenChanged", directSignals[3].MemberName);
        Assert.Equal("add", directSignals[3].Detail);
        Assert.Equal(99, directSignals[3].Detail2);

        // 2. Clear and verify live IMacAccessibilityPatternProvider event subscription bridges automatically
        bridge.ClearEmittedSignals();
        Assert.Empty(bridge.RecentEmittedSignals);

        builder.NotifyFocusChanged(input);
        builder.NotifyValueChanged(input, "init", "run");
        builder.NotifyStructureChanged(stack);
        builder.NotifyLiveRegionChanged(liveLabel, "Alert triggered");

        IReadOnlyList<AtSpiSignalRecord> bridgedSignals = bridge.RecentEmittedSignals;
        Assert.Equal(4, bridgedSignals.Count);
        Assert.Contains(bridgedSignals, s => s.MemberName == "StateChanged" && s.Detail == "focused");
        Assert.Contains(bridgedSignals, s => s.MemberName == "TextChanged" && s.Payload == "run");
        Assert.Contains(bridgedSignals, s => s.MemberName == "ChildrenChanged" && s.Detail == "add");
        Assert.Contains(bridgedSignals, s => s.MemberName == "Announcement" && s.Detail == "assertive" && s.Payload == "Alert triggered");
    }

    [Fact]
    public void LinuxAtSpi_TryConnectToAtSpiBus_DegradesGracefullyWithoutThrowingWhenBusAbsent()
    {
        using var bridge = new LinuxAccessibilityBridge();
        bool connected = bridge.TryConnectToAtSpiBus("MacUI.Sharp.Tests");

        if (!LinuxAccessibilityBridge.IsAtSpiBusAvailable)
        {
            Assert.False(connected);
            Assert.False(bridge.IsBusConnected);
            Assert.False(string.IsNullOrWhiteSpace(bridge.LastBusError));
        }

        // Disconnect and Dispose must always remain idempotent and exception-free
        bridge.Disconnect();
        bridge.Disconnect();
        Assert.False(bridge.IsBusConnected);
    }

    // =========================================================================
    // 6. Series 0.8 Integrated Freeze Smoke (2 tests)
    // =========================================================================

    [Fact]
    public void Series08Freeze_IntegratedWindow_CustomThemeStyleSheetTooltipNewControlsAndA11y_RenderAndHitTestCleanly()
    {
        MacTheme customTheme = MacTheme.CreateCustom(
            MacThemeMode.Dark,
            MacVisualStyle.LiquidGlass,
            MacColor.FromHex("#0A84FF"));

        var headerLabel = new MacLabel("Series 0.8 Freeze Dashboard");
        headerLabel.AddClass("freeze-title");

        var tabStrip = new MacTabStrip { Height = 34f };
        tabStrip.AddTab(new MacTabStripItem("Overview"))
                .AddTab(new MacTabStripItem("Telemetry"))
                .AddTab(new MacTabStripItem("Preview"));
        tabStrip.SelectedIndex = 0;

        var dateTimePicker = new MacDateTimePicker(new DateTime(2026, 12, 15, 10, 30, 0))
        {
            Tooltip = "Release freeze timestamp"
        };

        var actionButton = new MacPushButton("Export Report", MacButtonVariant.Primary)
        {
            Tooltip = "Export diagnostics report",
            TooltipShortcut = "Ctrl+E",
            AutomationId = "export-report-btn"
        };

        var dataGrid = new MacDataGrid { AutomationId = "freeze-grid" };
        dataGrid.AddColumn(new MacDataGridColumn("Metric", "Metric", 160f))
                .AddColumn(new MacDataGridColumn("Status", "Status", 120f));
        dataGrid.AddItem(new MacDataGridRow(("Metric", "Controls"), ("Status", "125+ Pass")));
        dataGrid.AddItem(new MacDataGridRow(("Metric", "TFMs"), ("Status", "5/5 Green")));
        dataGrid.Selection.Select(0);

        var collectionView = new MacCollectionView
        {
            Name = "Release Artifacts",
            ItemWidth = 100f,
            ItemHeight = 56f,
            ItemsSource = new object[] { "Win32 UIA", "Linux AT-SPI2", "Skia API", "Wayland", "X11", "NativeAOT" },
            ItemLabelSelector = obj => obj?.ToString() ?? string.Empty
        };
        collectionView.SelectedIndex = 0;

        var chart = new MacChart("Frame Time (ms)", "P99", MacChartType.Area);
        chart.AddSeries("P99", new[]
        {
            new MacChartPoint("RC1", 4.2),
            new MacChartPoint("RC2", 3.8),
            new MacChartPoint("RC3", 3.5),
            new MacChartPoint("RC4", 3.1)
        });

        using var webView = new MacWebView { ShowAddressChrome = true };
        webView.NavigateToString("<html><head><title>Freeze Preview</title></head><body>OK</body></html>");

        var topBar = new MacStackPanel { Orientation = MacOrientation.Horizontal, Spacing = 12f };
        topBar.AddChild(headerLabel);
        topBar.AddChild(dateTimePicker);
        topBar.AddChild(actionButton);

        var layoutGrid = new MacGrid
        {
            ColumnSpacing = 10f,
            RowSpacing = 10f,
            Padding = new MacThickness(12f)
        };
        layoutGrid.AddColumn(MacGridLength.Star(1f))
                  .AddColumn(MacGridLength.Star(1f));
        layoutGrid.AddRow(MacGridLength.Auto)
                  .AddRow(MacGridLength.Auto)
                  .AddRow(MacGridLength.Pixels(170f))
                  .AddRow(MacGridLength.Pixels(170f));

        layoutGrid.Add(topBar, row: 0, col: 0, rowSpan: 1, colSpan: 2);
        layoutGrid.Add(tabStrip, row: 1, col: 0, rowSpan: 1, colSpan: 2);
        layoutGrid.Add(dataGrid, row: 2, col: 0);
        layoutGrid.Add(collectionView, row: 2, col: 1);
        layoutGrid.Add(chart, row: 3, col: 0);
        layoutGrid.Add(webView, row: 3, col: 1);

        var styleSheet = new MacStyleSheet()
            .Add(MacStyle.ForType<MacLabel>("freeze-title").Set<MacLabel>(l => l.FontSize = 18f));
        int applied = styleSheet.ApplyToSubtree(layoutGrid);
        Assert.Equal(1, applied);
        Assert.Equal(18f, headerLabel.FontSize);

        MacWindowRoot root = HostInWindow(
            layoutGrid,
            width: 960f,
            height: 640f,
            theme: customTheme,
            title: "Series 0.8 Freeze Smoke");

        // Trigger MacTooltipService overlay on the action button
        root.TooltipService.ShowImmediate(actionButton, "Export diagnostics report", "Ctrl+E");
        Assert.True(root.TooltipService.IsTooltipVisible);

        // Render full window balanced with finite draw coordinates
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(960f, 640f));
        Assert.Equal(0, canvas.SaveDepth);
        Assert.NotEmpty(canvas.Records);
        AssertCanvasCoordinatesFinite(canvas);
        Assert.Contains(canvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "Export diagnostics report");
        root.TooltipService.Hide();

        // Verify accessibility tree & hit-testing across all embedded controls
        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();
        Assert.Equal(MacAccessibilityRole.Window, tree.Role);
        Assert.Equal("Series 0.8 Freeze Smoke", tree.Name);

        MacAccessibilityNode? tabStripNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(tabStrip));
        MacAccessibilityNode? dtpNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(dateTimePicker));
        MacAccessibilityNode? webNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(webView));
        MacAccessibilityNode? gridNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(dataGrid));
        MacAccessibilityNode? colNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(collectionView));
        MacAccessibilityNode? chartNode = FindNodeByRuntimeId(tree, MacAccessibilityTreeBuilder.GetRuntimeId(chart));

        Assert.NotNull(tabStripNode);
        Assert.NotNull(dtpNode);
        Assert.NotNull(webNode);
        Assert.NotNull(gridNode);
        Assert.NotNull(colNode);
        Assert.NotNull(chartNode);

        Assert.Equal(3, tabStripNode!.Children.Count);
        Assert.Equal("Freeze Preview", webNode!.Name);
        Assert.Equal(MacAccessibilityRole.DataGrid, gridNode!.Role);
        Assert.NotEmpty(colNode!.Children);
        Assert.Equal(MacAccessibilityRole.Chart, chartNode!.Role);
        Assert.Equal("Frame Time (ms)", chartNode.Name);

        // Hit-test an embedded button inside the window root
        MacPoint buttonCenter = actionButton.TransformRectToWindow(actionButton.Bounds).Center;
        MacAccessibilityNode? hit = builder.HitTestAccessibilityNode(buttonCenter);
        Assert.NotNull(hit);
        Assert.Equal(MacAccessibilityTreeBuilder.GetRuntimeId(actionButton), hit!.RuntimeId);
        Assert.Equal("Export Report", hit.Name);
    }

    [Fact]
    public void Series08Freeze_CrossPlatformAccessibilityProjection_Win32UiaAndLinuxAtSpiWalkSameIntegratedTree()
    {
        var pushButton = new MacPushButton("Save Workspace") { AutomationId = "btn-save" };
        var checkBox = new MacCheckBox("Enable Telemetry", isChecked: true);
        var slider = new MacSlider(0d, 100d, 60d) { Name = "Zoom Level" };
        var textField = new MacTextField("Search") { Text = "Accessibility" };
        var dataGrid = new MacDataGrid { Height = 100f };
        dataGrid.AddColumn(new MacDataGridColumn("Backend", "Backend", 140f));
        dataGrid.AddItem(new MacDataGridRow(("Backend", "Win32 UIA")));
        dataGrid.AddItem(new MacDataGridRow(("Backend", "Linux AT-SPI2")));
        var treeView = new MacTreeView { Height = 90f };
        treeView.AddRoot(new MacTreeNode("root-a11y", "Screen Readers"));
        var tabStrip = new MacTabStrip { Height = 34f };
        tabStrip.AddTab(new MacTabStripItem("Summary")).AddTab(new MacTabStripItem("Tree"));

        var stack = new MacStackPanel { Orientation = MacOrientation.Vertical, Spacing = 6f, Padding = new MacThickness(10f) };
        stack.AddChild(pushButton);
        stack.AddChild(checkBox);
        stack.AddChild(slider);
        stack.AddChild(textField);
        stack.AddChild(dataGrid);
        stack.AddChild(treeView);
        stack.AddChild(tabStrip);

        MacWindowRoot root = HostInWindow(stack, width: 720f, height: 520f, title: "Cross-Platform A11y");
        var builder = new MacAccessibilityTreeBuilder(root);
        var uia = new Win32AccessibilityProvider(IntPtr.Zero, builder, dpiScale: 1f);
        using var linuxBridge = new LinuxAccessibilityBridge { Provider = builder };

        try
        {
            // Win32 UIA projection checks
            Assert.Equal("Cross-Platform A11y", uia.GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId));
            IRawElementProviderFragment? btnFrag = FindUiaFragmentByRuntimeId(uia, MacAccessibilityTreeBuilder.GetRuntimeId(pushButton));
            Assert.NotNull(btnFrag);
            Assert.Equal("btn-save", ((IRawElementProviderSimple)btnFrag!).GetPropertyValue(Win32AccessibilityProvider.UiaAutomationIdPropertyId));
            Assert.IsAssignableFrom<IInvokeProvider>(((IRawElementProviderSimple)btnFrag).GetPatternProvider(Win32AccessibilityProvider.UiaInvokePatternId));

            // Linux AT-SPI2 projection checks
            string summary = linuxBridge.ExportSummary();
            Assert.False(string.IsNullOrWhiteSpace(summary));
            Assert.Contains("[frame] \"Cross-Platform A11y\"", summary, StringComparison.Ordinal);
            Assert.Contains("[push-button] \"Save Workspace\"", summary, StringComparison.Ordinal);
            Assert.Contains("[check-box] \"Enable Telemetry\"", summary, StringComparison.Ordinal);
            Assert.Contains("[slider] \"Zoom Level\"", summary, StringComparison.Ordinal);
            Assert.Contains("[text] \"Search\"", summary, StringComparison.Ordinal);
            Assert.Contains("[table] \"Data Grid\"", summary, StringComparison.Ordinal);
            Assert.Contains("[tree] \"Tree View\"", summary, StringComparison.Ordinal);
            Assert.Contains("[page-tab-list] \"Tab Strip\"", summary, StringComparison.Ordinal);
        }
        finally
        {
            uia.Disconnect();
        }
    }
}
