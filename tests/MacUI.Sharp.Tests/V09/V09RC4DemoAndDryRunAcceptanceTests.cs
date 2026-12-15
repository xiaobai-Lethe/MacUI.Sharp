using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using MacNotes;
using MacNotes.ViewModels;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.V09;

/// <summary>
/// Comprehensive 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 pre-flight dry-run
/// acceptance gate suite validating packaging contracts, strict 5-TFM enforcement, sample/demo
/// and bilingual documentation hygiene (including Markdown code-fence balance), release workflow
/// SemVer tag mapping for RC &amp; Beta channels, offscreen Skia rendering determinism across all
/// four Theme/Style pairs, and dynamic <see cref="MacFrameworkInfo"/> version synchronization.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V09RC4DemoAndDryRunAcceptanceTests : IDisposable
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private static readonly string[] ExpectedTargetFrameworks =
    {
        "net48",
        "net8.0",
        "net9.0",
        "net10.0",
        "net11.0"
    };

    private static readonly (string PackageId, string RelativeProjectPath)[] LibraryNuGetProjects =
    {
        ("MacUI.Sharp", "src/MacUI.Sharp/MacUI.Sharp.csproj"),
        ("MacUI.Sharp.Skia", "src/MacUI.Sharp.Skia/MacUI.Sharp.Skia.csproj"),
        ("MacUI.Sharp.Win32", "src/MacUI.Sharp.Win32/MacUI.Sharp.Win32.csproj"),
        ("MacUI.Sharp.Linux", "src/MacUI.Sharp.Linux/MacUI.Sharp.Linux.csproj"),
        ("MacUI.Sharp.Desktop", "src/MacUI.Sharp.Desktop/MacUI.Sharp.Desktop.csproj"),
        ("MacUI.Sharp.Headless", "src/MacUI.Sharp.Headless/MacUI.Sharp.Headless.csproj")
    };

    private const string TemplatesProjectRelativePath =
        "templates/MacUI.Sharp.Templates/MacUI.Sharp.Templates.csproj";

    private static readonly string[] AllSevenPackageIds =
    {
        "MacUI.Sharp",
        "MacUI.Sharp.Skia",
        "MacUI.Sharp.Win32",
        "MacUI.Sharp.Linux",
        "MacUI.Sharp.Desktop",
        "MacUI.Sharp.Headless",
        "MacUI.Sharp.Templates"
    };

    private static readonly string[] ExpectedProStudioPartialFiles =
    {
        "ProStudioPage.cs",
        "ProStudioPage.IconsAndDragDrop.cs",
        "ProStudioPage.FormsAndWindowStudio.cs",
        "ProStudioPage.EditorsAndWorkspace.cs"
    };

    private static readonly string[] ExpectedMacNotesCoreFiles =
    {
        "Program.cs",
        "MacNotesWindowFactory.cs",
        "Models/NoteModels.cs",
        "Services/NoteStore.cs",
        "ViewModels/MacNotesViewModel.cs"
    };

    private static readonly string[] ForbiddenMacOsDirectoryTokens =
    {
        "MacOS",
        "OSX",
        "Darwin",
        "AppKit",
        "Cocoa"
    };

    private static readonly string[] ForbiddenDirectDocTokens =
    {
        "<TargetFramework>netstandard2.0",
        "<TargetFrameworks>netstandard2.0",
        ";netstandard2.0",
        "netstandard2.0;",
        "lib/netstandard2.0",
        "MacUI.Sharp.MacOS",
        "MacUI.Sharp.OSX",
        "MacUI.Sharp.Darwin",
        "UseMacOSPlatform",
        "MacOSPlatformHost",
        "AppKit",
        "Cocoa"
    };

    private static readonly string[] ExclusionNegationCues =
    {
        "不含",
        "不发布",
        "不支持",
        "不提供",
        "不维护",
        "无需",
        "不受",
        "没有",
        "无 ",
        "非 ",
        "移除",
        "no ",
        "not ",
        "without ",
        "zero ",
        "none",
        "avoiding",
        "exclud",
        "never ",
        "non-",
        "dropped",
        "removed"
    };

    private static readonly (MacThemeMode Mode, MacVisualStyle Style)[] AllFourThemeStylePairs =
    {
        (MacThemeMode.Light, MacVisualStyle.LiquidGlass),
        (MacThemeMode.Dark, MacVisualStyle.LiquidGlass),
        (MacThemeMode.Light, MacVisualStyle.Classic),
        (MacThemeMode.Dark, MacVisualStyle.Classic)
    };

    private static readonly Regex SemVer2Regex = new(
        @"^\d+\.\d+\.\d+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex TwoPartVersionRegex = new(
        @"^(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)$",
        RegexOptions.CultureInvariant);

    private static readonly Regex ThreePartVersionRegex = new(
        @"^(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)$",
        RegexOptions.CultureInvariant);

    private static readonly Regex BarePreReleaseChannelRegex = new(
        @"^(rc|beta|alpha|preview)$",
        RegexOptions.CultureInvariant);

    private static readonly Regex NumberedPreReleaseChannelRegex = new(
        @"^(rc|beta|alpha|preview)(?:[.-]?(\d+))$",
        RegexOptions.CultureInvariant);

    private static readonly Regex ValidPreReleaseRegex = new(
        @"^(?:0|[1-9]\d*|[0-9a-z-]*[a-z-][0-9a-z-]*)(?:\.(?:0|[1-9]\d*|[0-9a-z-]*[a-z-][0-9a-z-]*))*$",
        RegexOptions.CultureInvariant);

    private static readonly Regex MacOsBackendMentionRegex = new(
        @"(?:macOS\s+(?:platform\s+)?backend|macOS\s+host|macOS\s*平台后端|macOS\s*后端)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MacOsSupportMatrixRowRegex = new(
        @"\|\s*\*?\*?`?macOS`?\*?\*?\s*\|\s*(?:✅|✔|Supported|支持)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public V09RC4DemoAndDryRunAcceptanceTests()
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
        MacScreen.RegisterProvider(null);
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
    }

    private static string ResolveRepositoryRoot()
    {
        string? current = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(current))
        {
            string candidate = Path.Combine(current!, "MacUI.Sharp.sln");
            if (File.Exists(candidate))
                return current!;

            DirectoryInfo? parent = Directory.GetParent(current!);
            current = parent?.FullName;
        }

        throw new DirectoryNotFoundException(
            "Could not locate MacUI.Sharp.sln walking upward from AppContext.BaseDirectory: " + AppContext.BaseDirectory);
    }

    private static string ResolveRepoPath(string repoRoot, string relativeForwardSlashPath)
    {
        string[] segments = relativeForwardSlashPath.Split('/');
        string fullPath = repoRoot;
        for (int i = 0; i < segments.Length; i++)
        {
            fullPath = Path.Combine(fullPath, segments[i]);
        }

        return fullPath;
    }

    private static string GetRepoRelativePath(string repoRoot, string fullPath)
    {
        string normalizedRoot = repoRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase) &&
            fullPath.Length > normalizedRoot.Length)
        {
            return fullPath
                .Substring(normalizedRoot.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace('\\', '/');
        }

        return fullPath.Replace('\\', '/');
    }

    private static bool IsExcludedBuildOrDependencyPath(string fullPath)
    {
        string normalized = "/" + fullPath.Replace('\\', '/') + "/";
        return normalized.IndexOf("/bin/", StringComparison.OrdinalIgnoreCase) >= 0 ||
               normalized.IndexOf("/obj/", StringComparison.OrdinalIgnoreCase) >= 0 ||
               normalized.IndexOf("/node_modules/", StringComparison.OrdinalIgnoreCase) >= 0 ||
               normalized.IndexOf("/.vitepress/", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static XmlDocument LoadXmlDocument(string path)
    {
        Assert.True(File.Exists(path), "Expected XML file at: " + path);
        var doc = new XmlDocument();
        doc.Load(path);
        return doc;
    }

    private static string ReadSingleProperty(XmlDocument doc, string propertyName, string fileDisplayName)
    {
        XmlNode? node = doc.SelectSingleNode("//PropertyGroup/" + propertyName);
        Assert.True(node != null, "Missing <" + propertyName + "> in " + fileDisplayName + ".");
        string value = (node!.InnerText ?? string.Empty).Trim();
        Assert.False(
            string.IsNullOrWhiteSpace(value),
            "Expected non-empty <" + propertyName + "> in " + fileDisplayName + ".");
        return value;
    }

    private static string ReadDirectoryBuildPropsVersion(string repoRoot)
    {
        string propsPath = ResolveRepoPath(repoRoot, "Directory.Build.props");
        XmlDocument propsDoc = LoadXmlDocument(propsPath);
        string version = ReadSingleProperty(propsDoc, "Version", "Directory.Build.props");
        Assert.True(
            SemVer2Regex.IsMatch(version),
            "Directory.Build.props <Version> is not valid SemVer 2.0: '" + version + "'.");
        return version;
    }

    private static bool ContainsOrdinalIgnoreCase(string? source, string value)
    {
        return !string.IsNullOrEmpty(source) &&
               source!.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool HasExclusionCue(string line)
    {
        for (int i = 0; i < ExclusionNegationCues.Length; i++)
        {
            if (ContainsOrdinalIgnoreCase(line, ExclusionNegationCues[i]))
                return true;
        }

        return false;
    }

    private static void AssertZeroForbiddenSourceTerms(string content, string relativePath)
    {
        Assert.False(
            content.IndexOf("渲染管线", StringComparison.Ordinal) >= 0,
            "Forbidden terminology '渲染管线' found in " + relativePath + " (must use '渲染API').");
        Assert.False(
            ContainsOrdinalIgnoreCase(content, "Migration Guide"),
            "Forbidden term 'Migration Guide' found in " + relativePath + ".");
        Assert.False(
            content.IndexOf("框架迁移指南", StringComparison.Ordinal) >= 0,
            "Forbidden term '框架迁移指南' found in " + relativePath + ".");
        Assert.False(
            ContainsOrdinalIgnoreCase(content, "TargetFramework>netstandard2.0"),
            "Forbidden netstandard2.0 target found in " + relativePath + ".");
        Assert.False(
            ContainsOrdinalIgnoreCase(content, "TargetFrameworks>netstandard2.0"),
            "Forbidden netstandard2.0 target found in " + relativePath + ".");
    }

    /// <summary>
    /// Verifies CommonMark-compliant fenced code block balance across a Markdown document,
    /// accurately supporting 3-backtick, 4-backtick, N-backtick, tilde, indented, and
    /// blockquoted fences (including nested 3-backtick snippets inside 4-backtick outer blocks).
    /// </summary>
    private static void AssertBalancedMarkdownCodeFences(string[] lines, string relativePath)
    {
        char openFenceChar = '\0';
        int openFenceLength = 0;
        int openFenceLine = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = StripLeadingWhitespaceAndBlockquoteMarkers(lines[i]);
            if (line.Length < 3)
                continue;

            char first = line[0];
            if (first != '`' && first != '~')
                continue;

            int runLength = 0;
            while (runLength < line.Length && line[runLength] == first)
                runLength++;

            if (runLength < 3)
                continue;

            string remainder = line.Substring(runLength);

            if (openFenceLength == 0)
            {
                // Per CommonMark, a backtick opening fence's info string cannot contain backticks
                // (otherwise it is an inline code span, not a fenced code block).
                if (first == '`' && remainder.IndexOf('`') >= 0)
                    continue;

                openFenceChar = first;
                openFenceLength = runLength;
                openFenceLine = i + 1;
            }
            else
            {
                // Per CommonMark, a closing fence must use the same fence character, have at least
                // as many characters as the opening fence, and contain only trailing whitespace.
                if (first == openFenceChar &&
                    runLength >= openFenceLength &&
                    string.IsNullOrWhiteSpace(remainder))
                {
                    openFenceChar = '\0';
                    openFenceLength = 0;
                    openFenceLine = 0;
                }
            }
        }

        Assert.True(
            openFenceLength == 0,
            "Unbalanced Markdown code fence in " + relativePath +
            ": opened with " + openFenceLength.ToString(CultureInfo.InvariantCulture) +
            " '" + openFenceChar + "' characters at line " +
            openFenceLine.ToString(CultureInfo.InvariantCulture) + " and never closed.");
    }

    private static string StripLeadingWhitespaceAndBlockquoteMarkers(string line)
    {
        int index = 0;
        while (index < line.Length)
        {
            char c = line[index];
            if (c == ' ' || c == '\t' || c == '>')
            {
                index++;
            }
            else
            {
                break;
            }
        }

        return index == 0 ? line : line.Substring(index);
    }

    /// <summary>
    /// Mirror of the SemVer normalization algorithm implemented in <c>.github/workflows/release.yml</c>
    /// (<c>prepare</c> job) to verify tag-to-package-version mapping across RC, Beta, Alpha, and GA releases.
    /// </summary>
    private static (string Version, bool IsPrerelease) MapReleaseTagToSemVer(string tag)
    {
        string trimmed = (tag ?? string.Empty).Trim();
        if (!trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("Release tag '" + tag + "' must start with 'v' or 'V'.");

        string raw = trimmed.Substring(1);
        int dashIndex = raw.IndexOf('-');
        string core;
        string pre;
        if (dashIndex >= 0)
        {
            core = raw.Substring(0, dashIndex);
            pre = raw.Substring(dashIndex + 1);
            if (string.IsNullOrWhiteSpace(pre))
                throw new FormatException("Release tag '" + tag + "' has a trailing '-' without a prerelease suffix.");
        }
        else
        {
            core = raw;
            pre = string.Empty;
        }

        if (TwoPartVersionRegex.IsMatch(core))
        {
            core += ".0";
        }
        else if (!ThreePartVersionRegex.IsMatch(core))
        {
            throw new FormatException("Release tag '" + tag + "' does not have a valid semantic version core.");
        }

        bool isPrerelease = !string.IsNullOrWhiteSpace(pre);
        if (isPrerelease)
        {
            pre = pre.ToLowerInvariant();
            Match bareMatch = BarePreReleaseChannelRegex.Match(pre);
            Match numberedMatch;

            if (bareMatch.Success)
            {
                pre = bareMatch.Groups[1].Value + ".1";
            }
            else if ((numberedMatch = NumberedPreReleaseChannelRegex.Match(pre)).Success)
            {
                string digits = numberedMatch.Groups[2].Value.TrimStart('0');
                if (digits.Length == 0)
                    digits = "0";
                pre = numberedMatch.Groups[1].Value + "." + digits;
            }

            if (!ValidPreReleaseRegex.IsMatch(pre))
                throw new FormatException("Release tag '" + tag + "' produced an invalid SemVer 2.0 prerelease suffix '" + pre + "'.");

            return (core + "-" + pre, true);
        }

        return (core, false);
    }

    private static void AssertValidPngHeader(byte[]? pngBytes)
    {
        Assert.NotNull(pngBytes);
        Assert.True(pngBytes!.Length > 1024, "Expected substantial rendered PNG payload (> 1024 bytes).");
        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], pngBytes[i]);
        }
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

    private static void AssertDistinctLightAndDarkOutput(byte[] lightPng, byte[] darkPng, string label)
    {
        MacImageDiffResult diff = MacSnapshotAssert.ComparePngBytes(
            lightPng,
            darkPng,
            channelTolerance: 2,
            generateDiffImage: true);

        Assert.True(diff.DimensionsMatch, label + ": expected matching Light and Dark PNG dimensions.");
        Assert.True(diff.DifferentPixels > 0L, label + ": expected non-zero differing pixels between Light and Dark.");
        Assert.True(
            diff.DifferentPixelRatio > 0.20,
            label + ": expected > 20% pixel difference between Light and Dark, got " +
            diff.DifferentPixelRatio.ToString("P2", CultureInfo.InvariantCulture));
        Assert.True(
            diff.MaxChannelDelta >= 40,
            label + ": expected MaxChannelDelta >= 40 between Light and Dark, got " +
            diff.MaxChannelDelta.ToString(CultureInfo.InvariantCulture));
        Assert.False(diff.IsMatch(maxDifferentPixelRatio: 0.05), label + ": Light and Dark must not match.");
        AssertValidPngHeader(diff.DiffPngBytes);
    }

    private sealed class DashboardRecord
    {
        public DashboardRecord(int id, string component, string status)
        {
            Id = id;
            Component = component;
            Status = status;
        }

        public int Id { get; }
        public string Component { get; }
        public string Status { get; }
    }

    private static MacElement CreateCompositeDashboard()
    {
        var tabStrip = new MacTabStrip
        {
            Name = "DashboardTabStrip",
            AutomationId = "dashboard.tabs",
            ShowAddButton = true
        };
        tabStrip
            .AddTab("Overview")
            .AddTab("Telemetry")
            .AddTab("Release Gate");

        var datePicker = new MacDateTimePicker(
            new DateTime(2026, 12, 15, 10, 30, 0),
            ControlSize.Regular)
        {
            Name = "DashboardDateTimePicker",
            AutomationId = "dashboard.datetime",
            Width = 220f
        };

        var progressBar = new MacProgressBar(72d, 100d)
        {
            Name = "DashboardProgressBar",
            AutomationId = "dashboard.progress",
            Width = 240f,
            IsIndeterminate = false,
            VerticalAlignment = MacLayoutVerticalAlignment.Center
        };

        var statusLabel = new MacLabel("Pre-Flight Dry-Run: 72% Verified")
        {
            Name = "DashboardStatusLabel",
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var headerBar = new MacStackPanel(MacOrientation.Horizontal, 16f)
            .AddRange(datePicker, progressBar, statusLabel);

        var dataGrid = new MacDataGrid
        {
            Name = "DashboardDataGrid",
            AutomationId = "dashboard.grid",
            HeaderHeight = 30f,
            RowHeight = 28f
        };
        dataGrid.AddColumn(new MacDataGridColumn("Id", "ID", width: 64f, MacTextAlignment.End)
        {
            ValueSelector = row => ((DashboardRecord)row).Id.ToString(CultureInfo.InvariantCulture)
        });
        dataGrid.AddColumn(new MacDataGridColumn("Component", "Component", width: 200f)
        {
            ValueSelector = row => ((DashboardRecord)row).Component
        });
        dataGrid.AddColumn(new MacDataGridColumn("Status", "Status", width: 140f)
        {
            ValueSelector = row => ((DashboardRecord)row).Status
        });
        dataGrid.SetItems(new object[]
        {
            new DashboardRecord(1, "MacUI.Sharp Core", "Ready"),
            new DashboardRecord(2, "Skia Rendering API", "Verified"),
            new DashboardRecord(3, "Win32 / Linux Hosts", "Parity"),
            new DashboardRecord(4, "Headless Test SDK", "Deterministic")
        });

        var chart = new MacChart(
            title: "Cross-TFM Parity Score",
            subtitle: "Windows & Linux",
            chartType: MacChartType.Bar)
        {
            Name = "DashboardChart",
            AutomationId = "dashboard.chart",
            ShowLegend = true,
            ShowGridLines = true,
            ShowDataPoints = true,
            ValueFormat = "0.##"
        };
        chart
            .AddSeries("Windows", new[]
            {
                new MacChartPoint("net48", 98),
                new MacChartPoint("net8", 100),
                new MacChartPoint("net10", 100),
                new MacChartPoint("net11", 100)
            }, MacSystemColors.SystemBlue.Light)
            .AddSeries("Linux", new[]
            {
                new MacChartPoint("net48", 95),
                new MacChartPoint("net8", 100),
                new MacChartPoint("net10", 100),
                new MacChartPoint("net11", 100)
            }, MacSystemColors.SystemGreen.Light);

        var rootNode = new MacTreeNode("workspace", "MacUI.Sharp", MacIconGlyph.Folder);
        var srcNode = rootNode.AddChild("src", "src", MacIconGlyph.Folder);
        srcNode.AddChild("core", "MacUI.Sharp");
        srcNode.AddChild("skia", "MacUI.Sharp.Skia");
        srcNode.AddChild("headless", "MacUI.Sharp.Headless");
        rootNode.AddChild("samples", "samples/MacNotes", MacIconGlyph.Folder);

        var treeView = new MacTreeView
        {
            Name = "DashboardTreeView",
            AutomationId = "dashboard.tree",
            ShowCheckBoxes = true,
            CascadeCheckState = true,
            ShowIndentGuides = true,
            RowHeight = 26f
        };
        treeView.AddRoot(rootNode);
        treeView.Expand(rootNode);
        treeView.Expand(srcNode);
        treeView.SetChecked(srcNode, true);

        const string dashboardMarkdown =
            "# Pre-Flight Checklist\n\n" +
            "- [x] 5-TFM Zero-Warning Build (`net48`–`net11.0`)\n" +
            "- [x] Windows (Win32) & Linux (X11 / Wayland)\n" +
            "- [ ] Tag Release & Publish 7 NuGet Packages\n\n" +
            "```csharp\n" +
            "var banner = MacFrameworkInfo.FormatDiagnosticBanner();\n" +
            "```\n\n" +
            "中英文混排与 Skia 渲染API 离屏确定性验证。";

        var markdownView = new MacMarkdownView(dashboardMarkdown)
        {
            Name = "DashboardMarkdownView",
            AutomationId = "dashboard.markdown"
        };

        var grid = new MacGrid
        {
            Padding = new MacThickness(14f),
            RowSpacing = 12f,
            ColumnSpacing = 12f
        };
        grid.AddColumn(MacGridLength.Star(1f))
            .AddColumn(MacGridLength.Star(1f))
            .AddRow(MacGridLength.Auto)
            .AddRow(MacGridLength.Auto)
            .AddRow(MacGridLength.Star(1f))
            .AddRow(MacGridLength.Star(1f));

        grid.Add(tabStrip, row: 0, col: 0, rowSpan: 1, colSpan: 2);
        grid.Add(headerBar, row: 1, col: 0, rowSpan: 1, colSpan: 2);
        grid.Add(dataGrid, row: 2, col: 0);
        grid.Add(chart, row: 2, col: 1);
        grid.Add(treeView, row: 3, col: 0);
        grid.Add(markdownView, row: 3, col: 1);

        return grid;
    }

    // =========================================================================
    // 1. Strict 5-TFM, PackageValidation & Zero netstandard / macOS Backend Gate
    // =========================================================================

    [Fact]
    public void AllSevenNuGetProjects_EnforceStrictFiveTfms_PackageValidation_AndZeroNetStandard()
    {
        string repoRoot = ResolveRepositoryRoot();

        // 1. Validate Directory.Build.props strict 5-TFM matrix and package metadata
        string propsPath = ResolveRepoPath(repoRoot, "Directory.Build.props");
        string propsRaw = File.ReadAllText(propsPath, Encoding.UTF8);
        XmlDocument propsDoc = LoadXmlDocument(propsPath);

        string tfmList = ReadSingleProperty(propsDoc, "MacUITargetFrameworks", "Directory.Build.props");
        Assert.Equal("net48;net8.0;net9.0;net10.0;net11.0", tfmList);

        string[] parsedTfms = tfmList.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(ExpectedTargetFrameworks, parsedTfms);

        string version = ReadSingleProperty(propsDoc, "Version", "Directory.Build.props");
        Assert.True(
            SemVer2Regex.IsMatch(version),
            "Directory.Build.props <Version> must be valid SemVer 2.0, got: '" + version + "'.");
        Assert.Equal("NUGET_README.md", ReadSingleProperty(propsDoc, "PackageReadmeFile", "Directory.Build.props"));
        Assert.Equal("MIT", ReadSingleProperty(propsDoc, "PackageLicenseExpression", "Directory.Build.props"));
        Assert.Equal(MacFrameworkInfo.ProjectUrl, ReadSingleProperty(propsDoc, "PackageProjectUrl", "Directory.Build.props"));
        Assert.False(ContainsOrdinalIgnoreCase(propsRaw, "netstandard"), "Directory.Build.props must not reference netstandard.");
        AssertZeroForbiddenSourceTerms(propsRaw, "Directory.Build.props");

        // 2. Validate all 6 library NuGet .csproj files
        for (int i = 0; i < LibraryNuGetProjects.Length; i++)
        {
            (string expectedPackageId, string relativePath) = LibraryNuGetProjects[i];
            string fullPath = ResolveRepoPath(repoRoot, relativePath);
            Assert.True(File.Exists(fullPath), "Expected library NuGet project at: " + fullPath);

            string raw = File.ReadAllText(fullPath, Encoding.UTF8);
            XmlDocument doc = LoadXmlDocument(fullPath);

            string packageId = ReadSingleProperty(doc, "PackageId", relativePath);
            Assert.Equal(expectedPackageId, packageId);

            string targetFrameworks = ReadSingleProperty(doc, "TargetFrameworks", relativePath);
            Assert.True(
                string.Equals(targetFrameworks, "$(MacUITargetFrameworks)", StringComparison.Ordinal) ||
                string.Equals(targetFrameworks, "net48;net8.0;net9.0;net10.0;net11.0", StringComparison.Ordinal),
                relativePath + " must target strict 5-TFM $(MacUITargetFrameworks), got: " + targetFrameworks);

            Assert.Null(doc.SelectSingleNode("//PropertyGroup/TargetFramework"));

            string enablePkgVal = ReadSingleProperty(doc, "EnablePackageValidation", relativePath);
            Assert.True(
                string.Equals(enablePkgVal, "true", StringComparison.OrdinalIgnoreCase),
                relativePath + " must set <EnablePackageValidation>true</EnablePackageValidation>, got: " + enablePkgVal);

            string isTrimmable = ReadSingleProperty(doc, "IsTrimmable", relativePath);
            Assert.True(
                string.Equals(isTrimmable, "true", StringComparison.OrdinalIgnoreCase),
                relativePath + " must set <IsTrimmable>true</IsTrimmable>, got: " + isTrimmable);

            string isAotCompatible = ReadSingleProperty(doc, "IsAotCompatible", relativePath);
            Assert.True(
                string.Equals(isAotCompatible, "true", StringComparison.OrdinalIgnoreCase),
                relativePath + " must set <IsAotCompatible>true</IsAotCompatible>, got: " + isAotCompatible);

            Assert.False(ContainsOrdinalIgnoreCase(raw, "netstandard"), relativePath + " must not reference netstandard.");
            AssertZeroForbiddenSourceTerms(raw, relativePath);
        }

        // 3. Validate the 7th NuGet project: MacUI.Sharp.Templates + both template definitions
        string templatesCsprojPath = ResolveRepoPath(repoRoot, TemplatesProjectRelativePath);
        Assert.True(File.Exists(templatesCsprojPath), "Expected templates NuGet project at: " + templatesCsprojPath);

        string templatesRaw = File.ReadAllText(templatesCsprojPath, Encoding.UTF8);
        XmlDocument templatesDoc = LoadXmlDocument(templatesCsprojPath);
        Assert.Equal("MacUI.Sharp.Templates", ReadSingleProperty(templatesDoc, "PackageId", TemplatesProjectRelativePath));
        Assert.Equal("Template", ReadSingleProperty(templatesDoc, "PackageType", TemplatesProjectRelativePath));
        string includeBuildOutput = ReadSingleProperty(templatesDoc, "IncludeBuildOutput", TemplatesProjectRelativePath);
        Assert.True(
            string.Equals(includeBuildOutput, "false", StringComparison.OrdinalIgnoreCase),
            TemplatesProjectRelativePath + " must set <IncludeBuildOutput>false</IncludeBuildOutput>, got: " + includeBuildOutput);
        Assert.False(ContainsOrdinalIgnoreCase(templatesRaw, "netstandard"), TemplatesProjectRelativePath + " must not reference netstandard.");
        AssertZeroForbiddenSourceTerms(templatesRaw, TemplatesProjectRelativePath);

        string[] templateManifestPaths =
        {
            "templates/MacUI.Sharp.Templates/content/macui-app/.template.config/template.json",
            "templates/MacUI.Sharp.Templates/content/macui-mvvm/.template.config/template.json"
        };

        for (int i = 0; i < templateManifestPaths.Length; i++)
        {
            string relPath = templateManifestPaths[i];
            string fullPath = ResolveRepoPath(repoRoot, relPath);
            Assert.True(File.Exists(fullPath), "Expected template manifest at: " + fullPath);
            string json = File.ReadAllText(fullPath, Encoding.UTF8);

            for (int t = 0; t < ExpectedTargetFrameworks.Length; t++)
            {
                string choiceToken = "\"choice\": \"" + ExpectedTargetFrameworks[t] + "\"";
                Assert.Contains(choiceToken, json, StringComparison.Ordinal);
            }

            Assert.False(ContainsOrdinalIgnoreCase(json, "netstandard"), relPath + " must not expose netstandard.");
            AssertZeroForbiddenSourceTerms(json, relPath);
        }

        string[] templateProjectPaths =
        {
            "templates/MacUI.Sharp.Templates/content/macui-app/MacUIApp.csproj",
            "templates/MacUI.Sharp.Templates/content/macui-mvvm/MacUIMvvmApp.csproj"
        };

        for (int i = 0; i < templateProjectPaths.Length; i++)
        {
            string relPath = templateProjectPaths[i];
            string fullPath = ResolveRepoPath(repoRoot, relPath);
            Assert.True(File.Exists(fullPath), "Expected template project at: " + fullPath);
            string raw = File.ReadAllText(fullPath, Encoding.UTF8);
            Assert.Contains("Include=\"MacUI.Sharp.Desktop\"", raw, StringComparison.Ordinal);
            Assert.False(ContainsOrdinalIgnoreCase(raw, "netstandard"), relPath + " must not reference netstandard.");
            AssertZeroForbiddenSourceTerms(raw, relPath);
        }

        // 4. Verify zero macOS backend project exists in src/ or MacUI.Sharp.sln
        string srcDir = ResolveRepoPath(repoRoot, "src");
        Assert.True(Directory.Exists(srcDir), "Expected src/ directory at: " + srcDir);

        string[] srcSubDirs = Directory.GetDirectories(srcDir);
        var actualSrcDirNames = new List<string>(srcSubDirs.Length);
        for (int i = 0; i < srcSubDirs.Length; i++)
        {
            string dirName = Path.GetFileName(srcSubDirs[i]);
            actualSrcDirNames.Add(dirName);

            for (int f = 0; f < ForbiddenMacOsDirectoryTokens.Length; f++)
            {
                Assert.False(
                    ContainsOrdinalIgnoreCase(dirName, ForbiddenMacOsDirectoryTokens[f]),
                    "Unexpected macOS backend project directory in src/: " + dirName);
            }
        }

        actualSrcDirNames.Sort(StringComparer.Ordinal);
        string[] expectedSrcDirNames =
        {
            "MacUI.Sharp",
            "MacUI.Sharp.Desktop",
            "MacUI.Sharp.Headless",
            "MacUI.Sharp.Linux",
            "MacUI.Sharp.Skia",
            "MacUI.Sharp.Win32"
        };
        Assert.Equal(expectedSrcDirNames, actualSrcDirNames);

        string slnPath = ResolveRepoPath(repoRoot, "MacUI.Sharp.sln");
        string slnContent = File.ReadAllText(slnPath, Encoding.UTF8);
        for (int i = 0; i < LibraryNuGetProjects.Length; i++)
        {
            Assert.Contains("\"" + LibraryNuGetProjects[i].PackageId + "\"", slnContent, StringComparison.Ordinal);
        }

        for (int f = 0; f < ForbiddenMacOsDirectoryTokens.Length; f++)
        {
            Assert.False(
                ContainsOrdinalIgnoreCase(slnContent, ForbiddenMacOsDirectoryTokens[f]),
                "Unexpected macOS backend project reference in MacUI.Sharp.sln matching '" + ForbiddenMacOsDirectoryTokens[f] + "'.");
        }
    }

    // =========================================================================
    // 2. Demo Pages & MacNotes Sample Integrity & Hygiene Gate
    // =========================================================================

    [Fact]
    public void AllDemoPages_AndMacNotesSample_Exist_NonEmpty_AndFreeOfForbiddenTerms()
    {
        string repoRoot = ResolveRepositoryRoot();
        string slnContent = File.ReadAllText(ResolveRepoPath(repoRoot, "MacUI.Sharp.sln"), Encoding.UTF8);

        // 1. Verify both sample projects exist, compile as part of MacUI.Sharp.sln, and follow strict 5-TFM
        string[] sampleProjectPaths =
        {
            "samples/MacUI.Sharp.Demo/MacUI.Sharp.Demo.csproj",
            "samples/MacNotes/MacNotes.csproj"
        };

        Assert.Contains("samples\\MacUI.Sharp.Demo\\MacUI.Sharp.Demo.csproj", slnContent, StringComparison.Ordinal);
        Assert.Contains("samples\\MacNotes\\MacNotes.csproj", slnContent, StringComparison.Ordinal);

        for (int i = 0; i < sampleProjectPaths.Length; i++)
        {
            string relPath = sampleProjectPaths[i];
            string fullPath = ResolveRepoPath(repoRoot, relPath);
            Assert.True(File.Exists(fullPath), "Expected sample project at: " + fullPath);

            string raw = File.ReadAllText(fullPath, Encoding.UTF8);
            XmlDocument doc = LoadXmlDocument(fullPath);
            Assert.Equal("$(MacUITargetFrameworks)", ReadSingleProperty(doc, "TargetFrameworks", relPath));
            Assert.Contains("MacUI.Sharp.Desktop.csproj", raw, StringComparison.Ordinal);
            Assert.False(ContainsOrdinalIgnoreCase(raw, "netstandard2.0"), relPath + " must not target netstandard2.0.");
            AssertZeroForbiddenSourceTerms(raw, relPath);
        }

        // 2. Scan all Demo Pages (including all 4 modular ProStudioPage*.cs partials) + all Demo .cs files
        string demoPagesDir = ResolveRepoPath(repoRoot, "samples/MacUI.Sharp.Demo/Pages");
        Assert.True(Directory.Exists(demoPagesDir), "Expected Demo Pages directory at: " + demoPagesDir);

        for (int i = 0; i < ExpectedProStudioPartialFiles.Length; i++)
        {
            string partialPath = Path.Combine(demoPagesDir, ExpectedProStudioPartialFiles[i]);
            Assert.True(File.Exists(partialPath), "Expected modular ProStudioPage partial file at: " + partialPath);
        }

        string[] demoPageFiles = Directory.GetFiles(demoPagesDir, "*.cs", SearchOption.TopDirectoryOnly);
        Assert.True(
            demoPageFiles.Length >= 15,
            "Expected at least 15 Demo page files in samples/MacUI.Sharp.Demo/Pages/, found " +
            demoPageFiles.Length.ToString(CultureInfo.InvariantCulture) + ".");

        string demoRootDir = ResolveRepoPath(repoRoot, "samples/MacUI.Sharp.Demo");
        string[] allDemoCsFiles = Directory.GetFiles(demoRootDir, "*.cs", SearchOption.AllDirectories);
        int auditedDemoFiles = 0;

        for (int i = 0; i < allDemoCsFiles.Length; i++)
        {
            string fullPath = allDemoCsFiles[i];
            if (IsExcludedBuildOrDependencyPath(fullPath))
                continue;

            auditedDemoFiles++;
            string relPath = GetRepoRelativePath(repoRoot, fullPath);
            string content = File.ReadAllText(fullPath, Encoding.UTF8);
            Assert.False(string.IsNullOrWhiteSpace(content), "Expected non-empty Demo source file: " + relPath);
            AssertZeroForbiddenSourceTerms(content, relPath);
        }

        Assert.True(auditedDemoFiles >= demoPageFiles.Length);

        // 3. Scan samples/MacNotes/ source files and verify compiled assembly has zero netstandard references
        string macNotesDir = ResolveRepoPath(repoRoot, "samples/MacNotes");
        Assert.True(Directory.Exists(macNotesDir), "Expected samples/MacNotes directory at: " + macNotesDir);

        for (int i = 0; i < ExpectedMacNotesCoreFiles.Length; i++)
        {
            string coreFilePath = ResolveRepoPath(macNotesDir, ExpectedMacNotesCoreFiles[i]);
            Assert.True(File.Exists(coreFilePath), "Expected MacNotes source file at: " + coreFilePath);
        }

        string[] macNotesCsFiles = Directory.GetFiles(macNotesDir, "*.cs", SearchOption.AllDirectories);
        int auditedMacNotesFiles = 0;

        for (int i = 0; i < macNotesCsFiles.Length; i++)
        {
            string fullPath = macNotesCsFiles[i];
            if (IsExcludedBuildOrDependencyPath(fullPath))
                continue;

            auditedMacNotesFiles++;
            string relPath = GetRepoRelativePath(repoRoot, fullPath);
            string content = File.ReadAllText(fullPath, Encoding.UTF8);
            Assert.False(string.IsNullOrWhiteSpace(content), "Expected non-empty MacNotes source file: " + relPath);
            AssertZeroForbiddenSourceTerms(content, relPath);
        }

        Assert.True(auditedMacNotesFiles >= ExpectedMacNotesCoreFiles.Length);

        Assembly macNotesAssembly = typeof(MacNotesWindowFactory).Assembly;
        AssemblyName[] referenced = macNotesAssembly.GetReferencedAssemblies();
        for (int i = 0; i < referenced.Length; i++)
        {
            string refName = referenced[i].Name ?? string.Empty;
            Assert.False(
                ContainsOrdinalIgnoreCase(refName, "netstandard"),
                "Compiled MacNotes assembly must not reference netstandard (found '" + refName + "').");
        }
    }

    // =========================================================================
    // 3. README, NUGET_README, CHANGELOG & Full Bilingual Docs Hygiene + Fence Gate
    // =========================================================================

    [Fact]
    public void Readme_NuGetReadme_Changelog_AndAllBilingualDocs_PassHygieneAndFenceBalanceGate()
    {
        string repoRoot = ResolveRepositoryRoot();
        string activeVersion = ReadDirectoryBuildPropsVersion(repoRoot);

        // 1. Collect root Markdown documents + all Chinese & English docs/**/*.md files
        string[] requiredRootDocs =
        {
            "README.md",
            "README.en.md",
            "NUGET_README.md",
            "CHANGELOG.md"
        };

        var allMarkdownFiles = new List<string>(36);
        for (int i = 0; i < requiredRootDocs.Length; i++)
        {
            string fullPath = ResolveRepoPath(repoRoot, requiredRootDocs[i]);
            Assert.True(File.Exists(fullPath), "Expected root documentation file at: " + fullPath);
            allMarkdownFiles.Add(fullPath);
        }

        string docsRoot = ResolveRepoPath(repoRoot, "docs");
        Assert.True(Directory.Exists(docsRoot), "Expected docs/ directory at: " + docsRoot);

        string[] discoveredDocs = Directory.GetFiles(docsRoot, "*.md", SearchOption.AllDirectories);
        int zhDocCount = 0;
        int enDocCount = 0;

        for (int i = 0; i < discoveredDocs.Length; i++)
        {
            string fullPath = discoveredDocs[i];
            if (IsExcludedBuildOrDependencyPath(fullPath))
                continue;

            allMarkdownFiles.Add(fullPath);
            string rel = GetRepoRelativePath(repoRoot, fullPath);
            if (rel.StartsWith("docs/en/", StringComparison.OrdinalIgnoreCase))
                enDocCount++;
            else
                zhDocCount++;
        }

        Assert.True(zhDocCount >= 10, "Expected at least 10 Chinese docs under docs/, found " + zhDocCount.ToString(CultureInfo.InvariantCulture));
        Assert.True(enDocCount >= 8, "Expected at least 8 English docs under docs/en/, found " + enDocCount.ToString(CultureInfo.InvariantCulture));

        // 2. README.md & README.en.md conciseness + official Wiki links
        string[] conciseReadmes = { "README.md", "README.en.md" };
        for (int i = 0; i < conciseReadmes.Length; i++)
        {
            string relPath = conciseReadmes[i];
            string fullPath = ResolveRepoPath(repoRoot, relPath);
            string text = File.ReadAllText(fullPath, Encoding.UTF8);
            string[] lines = File.ReadAllLines(fullPath, Encoding.UTF8);

            Assert.Contains(MacFrameworkInfo.ProjectUrl, text, StringComparison.Ordinal);
            Assert.True(
                lines.Length >= 40 && lines.Length <= 260,
                relPath + " should remain concise (40..260 lines) and point to the Wiki; actual line count: " +
                lines.Length.ToString(CultureInfo.InvariantCulture) + ".");
        }

        // 3. CHANGELOG.md must include a release header section for the active Directory.Build.props <Version>
        string[] changelogLines = File.ReadAllLines(ResolveRepoPath(repoRoot, "CHANGELOG.md"), Encoding.UTF8);
        bool hasActiveVersionHeader = false;
        for (int i = 0; i < changelogLines.Length; i++)
        {
            string line = changelogLines[i];
            if (line.StartsWith("## ", StringComparison.Ordinal) &&
                line.IndexOf(activeVersion, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasActiveVersionHeader = true;
                break;
            }
        }

        Assert.True(
            hasActiveVersionHeader,
            "CHANGELOG.md must contain a '## ' release notes heading matching active Directory.Build.props <Version> '" + activeVersion + "'.");

        // 4. Audit EVERY Markdown file for forbidden terms, false netstandard2.0/macOS claims, and balanced code fences
        for (int i = 0; i < allMarkdownFiles.Count; i++)
        {
            string fullPath = allMarkdownFiles[i];
            string relPath = GetRepoRelativePath(repoRoot, fullPath);
            string content = File.ReadAllText(fullPath, Encoding.UTF8);
            string[] lines = File.ReadAllLines(fullPath, Encoding.UTF8);

            Assert.False(string.IsNullOrWhiteSpace(content), "Expected non-empty Markdown file: " + relPath);
            Assert.False(
                content.IndexOf("渲染管线", StringComparison.Ordinal) >= 0,
                "Forbidden terminology '渲染管线' found in " + relPath + " (must use '渲染API').");
            Assert.False(
                ContainsOrdinalIgnoreCase(content, "Migration Guide"),
                "Forbidden term 'Migration Guide' found in " + relPath + ".");
            Assert.False(
                content.IndexOf("框架迁移指南", StringComparison.Ordinal) >= 0,
                "Forbidden term '框架迁移指南' found in " + relPath + ".");

            for (int t = 0; t < ForbiddenDirectDocTokens.Length; t++)
            {
                string token = ForbiddenDirectDocTokens[t];
                Assert.False(
                    ContainsOrdinalIgnoreCase(content, token),
                    "Forbidden token '" + token + "' claiming netstandard2.0 or macOS backend support found in " + relPath + ".");
            }

            for (int lineIdx = 0; lineIdx < lines.Length; lineIdx++)
            {
                string line = lines[lineIdx];
                string location = relPath + ":" + (lineIdx + 1).ToString(CultureInfo.InvariantCulture);

                if (ContainsOrdinalIgnoreCase(line, "netstandard2.0"))
                {
                    Assert.True(
                        HasExclusionCue(line),
                        "Line mentioning netstandard2.0 without explicit exclusion/negation cue at " + location + ": " + line);
                }

                if (MacOsBackendMentionRegex.IsMatch(line))
                {
                    Assert.True(
                        HasExclusionCue(line),
                        "Line mentioning macOS backend without explicit exclusion/negation cue at " + location + ": " + line);
                }

                Assert.False(
                    MacOsSupportMatrixRowRegex.IsMatch(line),
                    "Forbidden macOS platform support matrix row at " + location + ": " + line);
            }

            AssertBalancedMarkdownCodeFences(lines, relPath);
        }

        // 5. VitePress bilingual config integrity
        string vitePressConfigPath = ResolveRepoPath(repoRoot, "docs/.vitepress/config.mts");
        Assert.True(File.Exists(vitePressConfigPath), "Expected VitePress config at: " + vitePressConfigPath);
        string vitePressConfig = File.ReadAllText(vitePressConfigPath, Encoding.UTF8);
        Assert.Contains("ignoreDeadLinks: false", vitePressConfig, StringComparison.Ordinal);
        Assert.Contains("zh-CN", vitePressConfig, StringComparison.Ordinal);
        Assert.Contains("en-US", vitePressConfig, StringComparison.Ordinal);
        AssertZeroForbiddenSourceTerms(vitePressConfig, "docs/.vitepress/config.mts");
    }

    // =========================================================================
    // 4. Release Workflow SemVer Mapping (RC + Beta + GA) & All 7 NuGet Packages
    // =========================================================================

    [Fact]
    public void ReleaseWorkflow_SupportsRcAndBetaSemVerMapping_AndAllSevenNuGetPackages()
    {
        string repoRoot = ResolveRepositoryRoot();
        string workflowPath = ResolveRepoPath(repoRoot, ".github/workflows/release.yml");
        Assert.True(File.Exists(workflowPath), "Expected release workflow at: " + workflowPath);

        string yml = File.ReadAllText(workflowPath, Encoding.UTF8);
        Assert.False(string.IsNullOrWhiteSpace(yml));
        AssertZeroForbiddenSourceTerms(yml, ".github/workflows/release.yml");

        // Strictly Windows & Linux runners only; zero macOS runner or netstandard2.0
        Assert.Contains("runs-on: windows-latest", yml, StringComparison.Ordinal);
        Assert.Contains("runs-on: ubuntu-latest", yml, StringComparison.Ordinal);
        Assert.False(ContainsOrdinalIgnoreCase(yml, "macos-latest"), "release.yml must not declare macos-latest runners.");
        Assert.False(ContainsOrdinalIgnoreCase(yml, "netstandard2.0"), "release.yml must not reference netstandard2.0.");
        Assert.False(ContainsOrdinalIgnoreCase(yml, "MacUI.Sharp.MacOS"), "release.yml must not reference a macOS backend package.");

        // All 5 strict TFMs are covered in release verification & demo packaging
        for (int i = 0; i < ExpectedTargetFrameworks.Length; i++)
        {
            Assert.Contains(ExpectedTargetFrameworks[i], yml, StringComparison.Ordinal);
        }

        // All 7 NuGet project paths are packed
        for (int i = 0; i < LibraryNuGetProjects.Length; i++)
        {
            Assert.Contains(LibraryNuGetProjects[i].RelativeProjectPath, yml, StringComparison.Ordinal);
        }

        Assert.Contains(TemplatesProjectRelativePath, yml, StringComparison.Ordinal);
        Assert.Contains("dotnet pack", yml, StringComparison.Ordinal);
        Assert.Contains("dotnet nuget push", yml, StringComparison.Ordinal);

        // All 7 NuGet packages (explicitly including MacUI.Sharp.Headless & MacUI.Sharp.Templates)
        // are both validated in ./nupkgs and pushed to NuGet.org
        for (int i = 0; i < LibraryNuGetProjects.Length; i++)
        {
            string pkgId = LibraryNuGetProjects[i].PackageId;
            Assert.Contains("\"" + pkgId + "\"", yml, StringComparison.Ordinal);
            Assert.Contains("nupkgs/" + pkgId + ".$version.nupkg", yml, StringComparison.Ordinal);
        }

        Assert.Contains("MacUI.Sharp.Templates.$version.nupkg", yml, StringComparison.Ordinal);
        Assert.Contains("nupkgs/MacUI.Sharp.Templates.$version.nupkg", yml, StringComparison.Ordinal);
        Assert.Contains("EnablePackageValidation=true", yml, StringComparison.Ordinal);

        // Verify the SemVer tag-mapping PowerShell logic supports 2-part cores, RC, Beta, Alpha & Preview channels
        Assert.Contains("$core = \"$core.0\"", yml, StringComparison.Ordinal);
        Assert.Contains("$version = \"$core-$pre\"", yml, StringComparison.Ordinal);

        bool supportsUnifiedChannelMapping =
            yml.IndexOf("rc|beta|alpha", StringComparison.Ordinal) >= 0 &&
            yml.IndexOf("$($Matches[1]).1", StringComparison.Ordinal) >= 0;
        bool supportsExplicitChannelMapping =
            yml.IndexOf("$pre -eq \"rc\"", StringComparison.Ordinal) >= 0 &&
            yml.IndexOf("$pre -eq \"beta\"", StringComparison.Ordinal) >= 0 &&
            yml.IndexOf("$pre = \"beta.1\"", StringComparison.Ordinal) >= 0;

        Assert.True(
            supportsUnifiedChannelMapping || supportsExplicitChannelMapping,
            "release.yml prepare job must normalize both RC and Beta prerelease tags (e.g. V0.9-RC4 -> 0.9.0-rc.4 and V1.0-BETA -> 1.0.0-beta.1).");

        // Execute exact SemVer mapping verification across RC, Beta, Alpha, Preview, and GA tags
        (string Tag, string ExpectedVersion, bool ExpectedPrerelease)[] mappingCases =
        {
            ("V0.9-RC", "0.9.0-rc.1", true),
            ("V0.9-RC4", "0.9.0-rc.4", true),
            ("v0.9.0-rc.4", "0.9.0-rc.4", true),
            ("V1.0-BETA", "1.0.0-beta.1", true),
            ("V1.0-BETA2", "1.0.0-beta.2", true),
            ("V1.0-BETA.2", "1.0.0-beta.2", true),
            ("V1.0-BETA-2", "1.0.0-beta.2", true),
            ("v1.0.0-beta.1", "1.0.0-beta.1", true),
            ("V1.0-RC1", "1.0.0-rc.1", true),
            ("V1.0-ALPHA", "1.0.0-alpha.1", true),
            ("V1.0-ALPHA3", "1.0.0-alpha.3", true),
            ("V1.0-PREVIEW", "1.0.0-preview.1", true),
            ("V1.0", "1.0.0", false),
            ("v1.0.0", "1.0.0", false)
        };

        for (int i = 0; i < mappingCases.Length; i++)
        {
            (string tag, string expectedVersion, bool expectedPrerelease) = mappingCases[i];
            (string actualVersion, bool actualPrerelease) = MapReleaseTagToSemVer(tag);
            Assert.Equal(expectedVersion, actualVersion);
            Assert.Equal(expectedPrerelease, actualPrerelease);
        }

        Assert.Throws<FormatException>(() => MapReleaseTagToSemVer("1.0.0"));
        Assert.Throws<FormatException>(() => MapReleaseTagToSemVer("V1-BETA"));
        Assert.Throws<FormatException>(() => MapReleaseTagToSemVer("V1.0-"));
        Assert.Throws<FormatException>(() => MapReleaseTagToSemVer("V01.0-BETA"));
    }

    // =========================================================================
    // 5. Headless Golden Determinism: MacNotes & Multi-Control Composite Dashboard
    // =========================================================================

    [Fact]
    public void HeadlessGoldenDeterminism_MacNotesAndCompositeDashboard_AcrossAllFourThemeStylePairs()
    {
        // --- Suite A: MacNotes Reference Desktop App across all 4 Theme/Style pairs ---
        var macNotesSnapshots = new Dictionary<(MacThemeMode Mode, MacVisualStyle Style), byte[]>(4);

        for (int i = 0; i < AllFourThemeStylePairs.Length; i++)
        {
            (MacThemeMode mode, MacVisualStyle style) = AllFourThemeStylePairs[i];

            using var vm = new MacNotesViewModel();
            vm.IsDarkMode.Value = mode == MacThemeMode.Dark;
            vm.UseLiquidGlass.Value = style == MacVisualStyle.LiquidGlass;

            MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: false);
            Assert.Equal(mode, root.Theme.Mode);
            Assert.Equal(style, root.Theme.Style);

            using var session = MacTestSession.FromWindow(root, width: 1024f, height: 680f, dpiScale: 1f);
            session.PumpUntilIdle();

            RecordingCanvas recorded = session.RenderToRecordingCanvas();
            Assert.Equal(0, recorded.SaveDepth);
            Assert.NotEmpty(recorded.Records);
            AssertCanvasCoordinatesFinite(recorded);

            byte[] png1 = session.RenderToPngBytes();
            byte[] png2 = session.RenderToPngBytes();
            AssertValidPngHeader(png1);
            AssertValidPngHeader(png2);

            MacImageDiffResult repeatDiff = MacSnapshotAssert.ComparePngBytes(png1, png2, channelTolerance: 0);
            Assert.True(repeatDiff.DimensionsMatch);
            Assert.Equal(1024, repeatDiff.Width);
            Assert.Equal(680, repeatDiff.Height);
            Assert.Equal(0L, repeatDiff.DifferentPixels);
            Assert.True(repeatDiff.IsMatch(maxDifferentPixelRatio: 0.0, maxChannelDelta: 0));

            macNotesSnapshots[(mode, style)] = png1;
        }

        AssertDistinctLightAndDarkOutput(
            macNotesSnapshots[(MacThemeMode.Light, MacVisualStyle.LiquidGlass)],
            macNotesSnapshots[(MacThemeMode.Dark, MacVisualStyle.LiquidGlass)],
            "MacNotes LiquidGlass");

        AssertDistinctLightAndDarkOutput(
            macNotesSnapshots[(MacThemeMode.Light, MacVisualStyle.Classic)],
            macNotesSnapshots[(MacThemeMode.Dark, MacVisualStyle.Classic)],
            "MacNotes Classic");

        // --- Suite B: Multi-Control Composite Dashboard across all 4 Theme/Style pairs ---
        var dashboardSnapshots = new Dictionary<(MacThemeMode Mode, MacVisualStyle Style), byte[]>(4);

        for (int i = 0; i < AllFourThemeStylePairs.Length; i++)
        {
            (MacThemeMode mode, MacVisualStyle style) = AllFourThemeStylePairs[i];
            MacTheme theme = mode == MacThemeMode.Dark
                ? MacTheme.Dark(style)
                : MacTheme.Light(style);

            MacElement dashboard = CreateCompositeDashboard();

            using var session = MacTestSession.Create(
                dashboard,
                width: 1080f,
                height: 720f,
                dpiScale: 1f,
                theme: theme);
            session.PumpUntilIdle();

            Assert.Equal(mode, session.Root.Theme.Mode);
            Assert.Equal(style, session.Root.Theme.Style);

            // Verify all 7 required controls mounted and laid out with non-empty bounds
            MacTabStrip? tabStrip = session.FindByName<MacTabStrip>("DashboardTabStrip");
            MacDateTimePicker? datePicker = session.FindByName<MacDateTimePicker>("DashboardDateTimePicker");
            MacProgressBar? progressBar = session.FindByName<MacProgressBar>("DashboardProgressBar");
            MacDataGrid? dataGrid = session.FindByName<MacDataGrid>("DashboardDataGrid");
            MacChart? chart = session.FindByName<MacChart>("DashboardChart");
            MacTreeView? treeView = session.FindByName<MacTreeView>("DashboardTreeView");
            MacMarkdownView? markdownView = session.FindByName<MacMarkdownView>("DashboardMarkdownView");

            Assert.NotNull(tabStrip);
            Assert.NotNull(datePicker);
            Assert.NotNull(progressBar);
            Assert.NotNull(dataGrid);
            Assert.NotNull(chart);
            Assert.NotNull(treeView);
            Assert.NotNull(markdownView);

            Assert.False(tabStrip!.Bounds.IsEmpty);
            Assert.False(datePicker!.Bounds.IsEmpty);
            Assert.False(progressBar!.Bounds.IsEmpty);
            Assert.False(dataGrid!.Bounds.IsEmpty);
            Assert.False(chart!.Bounds.IsEmpty);
            Assert.False(treeView!.Bounds.IsEmpty);
            Assert.False(markdownView!.Bounds.IsEmpty);

            RecordingCanvas recorded = session.RenderToRecordingCanvas();
            Assert.Equal(0, recorded.SaveDepth);
            Assert.NotEmpty(recorded.Records);
            AssertCanvasCoordinatesFinite(recorded);

            byte[] png1 = session.RenderToPngBytes();
            byte[] png2 = session.RenderToPngBytes();
            AssertValidPngHeader(png1);
            AssertValidPngHeader(png2);

            MacImageDiffResult repeatDiff = MacSnapshotAssert.ComparePngBytes(png1, png2, channelTolerance: 0);
            Assert.True(repeatDiff.DimensionsMatch);
            Assert.Equal(1080, repeatDiff.Width);
            Assert.Equal(720, repeatDiff.Height);
            Assert.Equal(0L, repeatDiff.DifferentPixels);
            Assert.True(repeatDiff.IsMatch(maxDifferentPixelRatio: 0.0, maxChannelDelta: 0));

            dashboardSnapshots[(mode, style)] = png1;
        }

        AssertDistinctLightAndDarkOutput(
            dashboardSnapshots[(MacThemeMode.Light, MacVisualStyle.LiquidGlass)],
            dashboardSnapshots[(MacThemeMode.Dark, MacVisualStyle.LiquidGlass)],
            "CompositeDashboard LiquidGlass");

        AssertDistinctLightAndDarkOutput(
            dashboardSnapshots[(MacThemeMode.Light, MacVisualStyle.Classic)],
            dashboardSnapshots[(MacThemeMode.Dark, MacVisualStyle.Classic)],
            "CompositeDashboard Classic");
    }

    // =========================================================================
    // 6. Dynamic MacFrameworkInfo & Directory.Build.props Synchronization Gate
    // =========================================================================

    [Fact]
    public void MacFrameworkInfo_MatchesDirectoryBuildPropsVersion_AndReportsFiveTfms()
    {
        string repoRoot = ResolveRepositoryRoot();
        string propsPath = ResolveRepoPath(repoRoot, "Directory.Build.props");
        XmlDocument propsDoc = LoadXmlDocument(propsPath);

        string expectedVersion = ReadSingleProperty(propsDoc, "Version", "Directory.Build.props");
        string expectedTfmList = ReadSingleProperty(propsDoc, "MacUITargetFrameworks", "Directory.Build.props");
        string expectedProjectUrl = ReadSingleProperty(propsDoc, "PackageProjectUrl", "Directory.Build.props");
        string expectedRepoUrl = ReadSingleProperty(propsDoc, "RepositoryUrl", "Directory.Build.props");

        Assert.True(
            SemVer2Regex.IsMatch(expectedVersion),
            "Directory.Build.props <Version> must be valid SemVer 2.0, got: '" + expectedVersion + "'.");
        Assert.Equal("MacUI.Sharp", MacFrameworkInfo.Name);
        Assert.Equal(expectedVersion, MacFrameworkInfo.Version);
        Assert.DoesNotContain("+", MacFrameworkInfo.Version, StringComparison.Ordinal);

        string[] expectedTfms = expectedTfmList.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(ExpectedTargetFrameworks, expectedTfms);
        Assert.Equal(expectedTfms, MacFrameworkInfo.SupportedTargetFrameworks);
        Assert.Equal(5, MacFrameworkInfo.SupportedTargetFrameworks.Count);
        Assert.DoesNotContain("netstandard2.0", MacFrameworkInfo.SupportedTargetFrameworks);

        Assert.Equal(2, MacFrameworkInfo.SupportedPlatforms.Count);
        Assert.Contains(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "Windows"));
        Assert.Contains(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "Linux"));
        Assert.DoesNotContain(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "macOS"));

        Assert.Equal(AllSevenPackageIds, MacFrameworkInfo.OfficialPackages);
        Assert.Equal(MacFrameworkInfo.ProjectUrl, expectedProjectUrl);
        Assert.Equal(MacFrameworkInfo.RepositoryUrl, expectedRepoUrl);

        string banner = MacFrameworkInfo.FormatDiagnosticBanner();
        Assert.False(string.IsNullOrWhiteSpace(banner));
        Assert.DoesNotContain("\r", banner, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", banner, StringComparison.Ordinal);
        Assert.Contains(MacFrameworkInfo.Name, banner, StringComparison.Ordinal);
        Assert.Contains(expectedVersion, banner, StringComparison.Ordinal);
        Assert.Contains("SkiaSharp", banner, StringComparison.Ordinal);
    }
}
