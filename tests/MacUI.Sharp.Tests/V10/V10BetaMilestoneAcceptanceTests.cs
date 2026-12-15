using System.Globalization;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using MacNotes;
using MacNotes.ViewModels;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V10;

/// <summary>
/// Crowning <c>V1.0-BETA</c> (<c>1.0.0-beta.1</c>) Milestone Acceptance Test suite validating
/// 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) version and metadata synchronization,
/// core control inventory and strict zero-<c>netstandard</c> assembly purity across all 6 runtime libraries,
/// <c>samples/MacNotes</c> with open <c>F12</c> DevTools rendering and accessibility across all four
/// Theme/Style pairs, offscreen Skia snapshot determinism and perceptual hash stability, and global
/// platform/package/terminology hygiene.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V10BetaMilestoneAcceptanceTests : IDisposable
{
    private const string ExpectedNuGetVersion = "1.0.0-beta.1";
    private const string ExpectedMilestoneTag = "V1.0-BETA";
    private const string ExpectedChangelogHeadingPrefix = "## [V1.0-BETA] (1.0.0-beta.1)";

    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private static readonly string[] ExpectedTargetFrameworks =
    {
        "net48",
        "net8.0",
        "net9.0",
        "net10.0",
        "net11.0"
    };

    private static readonly string[] ExpectedOfficialPackages =
    {
        "MacUI.Sharp",
        "MacUI.Sharp.Skia",
        "MacUI.Sharp.Win32",
        "MacUI.Sharp.Linux",
        "MacUI.Sharp.Desktop",
        "MacUI.Sharp.Headless",
        "MacUI.Sharp.Templates"
    };

    private static readonly (string ExpectedAssemblyName, Assembly LibraryAssembly)[] SixRuntimeLibraries =
    {
        ("MacUI.Sharp", typeof(MacElement).Assembly),
        ("MacUI.Sharp.Skia", typeof(SkiaSnapshotExporter).Assembly),
        ("MacUI.Sharp.Win32", typeof(Win32PlatformHost).Assembly),
        ("MacUI.Sharp.Linux", typeof(LinuxPlatformHost).Assembly),
        ("MacUI.Sharp.Desktop", typeof(MacDesktopApp).Assembly),
        ("MacUI.Sharp.Headless", typeof(MacTestSession).Assembly)
    };

    private static readonly (MacThemeMode Mode, MacVisualStyle Style)[] AllFourThemeStylePairs =
    {
        (MacThemeMode.Light, MacVisualStyle.LiquidGlass),
        (MacThemeMode.Dark, MacVisualStyle.LiquidGlass),
        (MacThemeMode.Light, MacVisualStyle.Classic),
        (MacThemeMode.Dark, MacVisualStyle.Classic)
    };

    private static readonly string[] TemplateProjectRelativePaths =
    {
        "templates/MacUI.Sharp.Templates/content/macui-app/MacUIApp.csproj",
        "templates/MacUI.Sharp.Templates/content/macui-mvvm/MacUIMvvmApp.csproj"
    };

    private static readonly string[] RepoSurfaceHygienePaths =
    {
        "Directory.Build.props",
        "README.md",
        "README.en.md",
        "NUGET_README.md",
        "CHANGELOG.md",
        "package.json",
        "docs/.vitepress/config.mts",
        ".github/workflows/ci.yml",
        ".github/workflows/release.yml",
        "templates/MacUI.Sharp.Templates/MacUI.Sharp.Templates.csproj",
        "templates/MacUI.Sharp.Templates/content/macui-app/MacUIApp.csproj",
        "templates/MacUI.Sharp.Templates/content/macui-app/.template.config/template.json",
        "templates/MacUI.Sharp.Templates/content/macui-mvvm/MacUIMvvmApp.csproj",
        "templates/MacUI.Sharp.Templates/content/macui-mvvm/.template.config/template.json"
    };

    private static readonly string[] ForbiddenRepoSurfaceTokens =
    {
        "渲染管线",
        "Migration Guide",
        "框架迁移指南",
        "<TargetFramework>netstandard2.0",
        "<TargetFrameworks>netstandard2.0",
        ";netstandard2.0",
        "netstandard2.0;",
        "MacUI.Sharp.MacOS",
        "MacUI.Sharp.OSX",
        "MacUI.Sharp.Darwin",
        "macos-latest"
    };

    private static readonly Regex PackageJsonVersionRegex = new(
        "\"version\"\\s*:\\s*\"1\\.0\\.0-beta\\.1\"",
        RegexOptions.CultureInvariant);

    public V10BetaMilestoneAcceptanceTests()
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

    private static bool ContainsOrdinalIgnoreCase(string? source, string value)
    {
        return !string.IsNullOrEmpty(source) &&
               source!.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static int CountOrdinalOccurrences(string source, string token)
    {
        int count = 0;
        int index = 0;
        while (index < source.Length)
        {
            int found = source.IndexOf(token, index, StringComparison.Ordinal);
            if (found < 0)
                break;

            count++;
            index = found + token.Length;
        }

        return count;
    }

    private static string NormalizeInformationalVersion(Assembly assembly)
    {
        if (Attribute.GetCustomAttribute(assembly, typeof(AssemblyInformationalVersionAttribute))
            is AssemblyInformationalVersionAttribute infoAttr &&
            !string.IsNullOrWhiteSpace(infoAttr.InformationalVersion))
        {
            string trimmed = infoAttr.InformationalVersion.Trim();
            int plusIndex = trimmed.IndexOf('+');
            return plusIndex >= 0 ? trimmed.Substring(0, plusIndex).TrimEnd() : trimmed;
        }

        Version? version = assembly.GetName().Version;
        return version != null ? version.ToString() : string.Empty;
    }

    private static void AssertValidPngHeader(byte[]? pngBytes)
    {
        Assert.NotNull(pngBytes);
        byte[] bytes = pngBytes!;
        Assert.True(bytes.Length > 1024, "Expected substantial rendered PNG payload (> 1024 bytes).");
        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], bytes[i]);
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

    private static void CollectAccessibilityNodes(MacAccessibilityNode node, List<MacAccessibilityNode> target)
    {
        target.Add(node);
        for (int i = 0; i < node.Children.Count; i++)
        {
            CollectAccessibilityNodes(node.Children[i], target);
        }
    }

    // =========================================================================
    // 1. V1.0-BETA Version, Templates, Docs, VitePress & Changelog Sync Gate
    // =========================================================================

    [Fact]
    public void V10Beta_Metadata_Templates_PackageJson_VitePress_AndChangelog_AreSynchronizedTo100Beta1()
    {
        string repoRoot = ResolveRepositoryRoot();

        // 1. Runtime MacFrameworkInfo version & diagnostic banner
        Assert.Equal("MacUI.Sharp", MacFrameworkInfo.Name);
        Assert.Equal(ExpectedNuGetVersion, MacFrameworkInfo.Version);
        Assert.DoesNotContain("+", MacFrameworkInfo.Version, StringComparison.Ordinal);

        string banner = MacFrameworkInfo.FormatDiagnosticBanner();
        Assert.Contains(ExpectedNuGetVersion, banner, StringComparison.Ordinal);

        // 2. Directory.Build.props version, strict 5-TFM matrix & release notes
        string propsPath = ResolveRepoPath(repoRoot, "Directory.Build.props");
        XmlDocument propsDoc = LoadXmlDocument(propsPath);
        Assert.Equal(ExpectedNuGetVersion, ReadSingleProperty(propsDoc, "Version", "Directory.Build.props"));
        Assert.Equal(
            "net48;net8.0;net9.0;net10.0;net11.0",
            ReadSingleProperty(propsDoc, "MacUITargetFrameworks", "Directory.Build.props"));

        string releaseNotes = ReadSingleProperty(propsDoc, "PackageReleaseNotes", "Directory.Build.props");
        Assert.Contains(ExpectedMilestoneTag, releaseNotes, StringComparison.Ordinal);
        Assert.Contains(ExpectedNuGetVersion, releaseNotes, StringComparison.Ordinal);

        // 3. package.json version synchronization
        string packageJsonPath = ResolveRepoPath(repoRoot, "package.json");
        Assert.True(File.Exists(packageJsonPath), "Expected package.json at: " + packageJsonPath);
        string packageJson = File.ReadAllText(packageJsonPath, Encoding.UTF8);
        Assert.True(
            PackageJsonVersionRegex.IsMatch(packageJson),
            "package.json must specify \"version\": \"1.0.0-beta.1\".");

        // 4. Official dotnet new templates (macui-app & macui-mvvm) package reference synchronization
        for (int i = 0; i < TemplateProjectRelativePaths.Length; i++)
        {
            string relPath = TemplateProjectRelativePaths[i];
            string fullPath = ResolveRepoPath(repoRoot, relPath);
            XmlDocument templateDoc = LoadXmlDocument(fullPath);

            XmlNode? desktopRef = templateDoc.SelectSingleNode("//ItemGroup/PackageReference[@Include='MacUI.Sharp.Desktop']");
            Assert.True(desktopRef != null, "Missing MacUI.Sharp.Desktop PackageReference in " + relPath + ".");

            XmlAttribute? versionAttr = desktopRef!.Attributes?["Version"];
            Assert.True(versionAttr != null, "Missing Version attribute on MacUI.Sharp.Desktop in " + relPath + ".");
            Assert.Equal(ExpectedNuGetVersion, versionAttr!.Value.Trim());
        }

        // 5. README.md, README.en.md, and NUGET_README.md synchronization
        string[] syncedReadmes = { "README.md", "README.en.md", "NUGET_README.md" };
        for (int i = 0; i < syncedReadmes.Length; i++)
        {
            string relPath = syncedReadmes[i];
            string fullPath = ResolveRepoPath(repoRoot, relPath);
            Assert.True(File.Exists(fullPath), "Expected README file at: " + fullPath);
            string content = File.ReadAllText(fullPath, Encoding.UTF8);

            Assert.Contains(ExpectedNuGetVersion, content, StringComparison.Ordinal);
            Assert.Contains(ExpectedMilestoneTag, content, StringComparison.Ordinal);
        }

        string nugetReadme = File.ReadAllText(ResolveRepoPath(repoRoot, "NUGET_README.md"), Encoding.UTF8);
        Assert.Contains("MacUI.Sharp.Desktop --version 1.0.0-beta.1", nugetReadme, StringComparison.Ordinal);
        Assert.Contains("MacUI.Sharp.Templates::1.0.0-beta.1", nugetReadme, StringComparison.Ordinal);

        // 6. VitePress bilingual config synchronization (zh-CN & en-US nav menus)
        string vitePressConfigPath = ResolveRepoPath(repoRoot, "docs/.vitepress/config.mts");
        Assert.True(File.Exists(vitePressConfigPath), "Expected VitePress config at: " + vitePressConfigPath);
        string vitePressConfig = File.ReadAllText(vitePressConfigPath, Encoding.UTF8);

        Assert.Contains("ignoreDeadLinks: false", vitePressConfig, StringComparison.Ordinal);
        Assert.True(
            CountOrdinalOccurrences(vitePressConfig, "text: 'V1.0-BETA'") >= 2,
            "docs/.vitepress/config.mts must expose V1.0-BETA navigation badges for both zh-CN and en-US locales.");
        Assert.True(
            CountOrdinalOccurrences(vitePressConfig, ExpectedNuGetVersion) >= 2,
            "docs/.vitepress/config.mts must reference 1.0.0-beta.1 release links for both zh-CN and en-US locales.");

        // 7. CHANGELOG.md top-most release entry synchronization
        string changelogPath = ResolveRepoPath(repoRoot, "CHANGELOG.md");
        Assert.True(File.Exists(changelogPath), "Expected CHANGELOG.md at: " + changelogPath);
        string[] changelogLines = File.ReadAllLines(changelogPath, Encoding.UTF8);

        string? firstReleaseHeading = null;
        for (int i = 0; i < changelogLines.Length; i++)
        {
            if (changelogLines[i].StartsWith("## ", StringComparison.Ordinal))
            {
                firstReleaseHeading = changelogLines[i];
                break;
            }
        }

        Assert.NotNull(firstReleaseHeading);
        Assert.StartsWith(ExpectedChangelogHeadingPrefix, firstReleaseHeading!, StringComparison.Ordinal);
    }

    // =========================================================================
    // 2. Core Control Inventory (> 125 Concrete Elements) & 6-Assembly 5-TFM Purity
    // =========================================================================

    [Fact]
    public void V10Beta_CoreControlInventory_Exceeds125Controls_WithStrictFiveTfmPurity()
    {
        Assembly coreAssembly = typeof(MacElement).Assembly;
        Type[] exportedTypes = coreAssembly.GetExportedTypes();

        var concreteElementTypes = new List<Type>(144);
        var controlsNamespaceTypes = new List<Type>(130);

        for (int i = 0; i < exportedTypes.Length; i++)
        {
            Type type = exportedTypes[i];
            if (!type.IsClass || type.IsAbstract || type.IsGenericTypeDefinition)
                continue;
            if (!typeof(MacElement).IsAssignableFrom(type) || type == typeof(MacElement))
                continue;

            concreteElementTypes.Add(type);

            string ns = type.Namespace ?? string.Empty;
            if (string.Equals(ns, "MacUI.Sharp.Controls", StringComparison.Ordinal) ||
                ns.StartsWith("MacUI.Sharp.Controls.", StringComparison.Ordinal))
            {
                controlsNamespaceTypes.Add(type);
            }
        }

        Assert.True(
            concreteElementTypes.Count > 125,
            "Expected > 125 concrete public MacElement subclasses in MacUI.Sharp, discovered " +
            concreteElementTypes.Count.ToString(CultureInfo.InvariantCulture) + ".");
        Assert.True(
            controlsNamespaceTypes.Count >= 120,
            "Expected at least 120 concrete public controls under MacUI.Sharp.Controls, discovered " +
            controlsNamespaceTypes.Count.ToString(CultureInfo.InvariantCulture) + ".");

        // Spot-check flagship core & Series 0.5–0.9 controls inside the discovered inventory
        Type[] flagshipControls =
        {
            typeof(MacWindowRoot),
            typeof(MacDataGrid),
            typeof(MacTreeDataGrid),
            typeof(MacChart),
            typeof(MacCodeEditor),
            typeof(MacMarkdownView),
            typeof(MacRichTextBlock),
            typeof(MacDrawingSurface),
            typeof(MacDateTimePicker),
            typeof(MacTabStrip),
            typeof(MacCollectionView),
            typeof(MacWebView)
        };

        for (int i = 0; i < flagshipControls.Length; i++)
        {
            Assert.Contains(flagshipControls[i], concreteElementTypes);
        }

        // Verify strict 5-TFM purity (zero netstandard references) and 1.0.0-beta.1 version stamp
        // across all 6 runtime library assemblies.
        Assert.Equal(6, SixRuntimeLibraries.Length);

        for (int i = 0; i < SixRuntimeLibraries.Length; i++)
        {
            (string expectedName, Assembly assembly) = SixRuntimeLibraries[i];
            string actualName = assembly.GetName().Name ?? string.Empty;
            Assert.Equal(expectedName, actualName);
            Assert.Equal(ExpectedNuGetVersion, NormalizeInformationalVersion(assembly));

            if (Attribute.GetCustomAttribute(assembly, typeof(TargetFrameworkAttribute))
                is TargetFrameworkAttribute tfmAttr)
            {
                Assert.False(
                    ContainsOrdinalIgnoreCase(tfmAttr.FrameworkName, "netstandard"),
                    actualName + " must not target netstandard (found '" + tfmAttr.FrameworkName + "').");
            }

            AssemblyName[] references = assembly.GetReferencedAssemblies();
            Assert.NotEmpty(references);

            for (int r = 0; r < references.Length; r++)
            {
                string refName = references[r].Name ?? string.Empty;
                Assert.False(
                    ContainsOrdinalIgnoreCase(refName, "netstandard"),
                    actualName + " must not reference netstandard (found reference '" + refName + "').");
            }
        }
    }

    // =========================================================================
    // 3. MacNotes + Open F12 DevTools Across All Four Theme/Style Combinations
    // =========================================================================

    [Fact]
    public void V10Beta_MacNotes_WithF12DevTools_RendersCleanlyInAllFourThemeStyleCombinations()
    {
        for (int i = 0; i < AllFourThemeStylePairs.Length; i++)
        {
            (MacThemeMode mode, MacVisualStyle style) = AllFourThemeStylePairs[i];

            using var vm = new MacNotesViewModel();
            vm.IsDarkMode.Value = mode == MacThemeMode.Dark;
            vm.UseLiquidGlass.Value = style == MacVisualStyle.LiquidGlass;

            MacWindowRoot root = MacNotesWindowFactory.CreateWindow(
                vm,
                enableDevTools: true,
                openDevTools: true);

            Assert.Equal(mode, root.Theme.Mode);
            Assert.Equal(style, root.Theme.Style);

            MacDevToolsOverlay? devToolsCandidate = root.DevToolsOverlay;
            Assert.NotNull(devToolsCandidate);
            MacDevToolsOverlay devTools = devToolsCandidate!;
            Assert.True(devTools.IsOpen);

            try
            {
                using var session = MacTestSession.FromWindow(root, width: 1280f, height: 800f, dpiScale: 1f);
                session.PumpUntilIdle();

                RecordingCanvas recorded = session.RenderToRecordingCanvas();
                Assert.Equal(0, recorded.SaveDepth);
                Assert.NotEmpty(recorded.Records);
                AssertCanvasCoordinatesFinite(recorded);

                Assert.False(devTools.PanelBounds.IsEmpty);
                Assert.True(devTools.PanelBounds.Width > 0f);
                Assert.True(devTools.PanelBounds.Height > 0f);
                Assert.NotEmpty(devTools.LastVisualTree);

                byte[] pngBytes = session.RenderToPngBytes();
                AssertValidPngHeader(pngBytes);

                var a11yBuilder = new MacAccessibilityTreeBuilder(root);
                MacAccessibilityNode treeRoot = a11yBuilder.BuildAccessibilityTree();
                Assert.Equal(MacAccessibilityRole.Window, treeRoot.Role);

                var allNodes = new List<MacAccessibilityNode>(64);
                CollectAccessibilityNodes(treeRoot, allNodes);
                Assert.NotEmpty(allNodes);
                Assert.DoesNotContain(allNodes, node => node.Role == MacAccessibilityRole.Custom);
            }
            finally
            {
                devTools.Dispose();
            }
        }
    }

    // =========================================================================
    // 4. Headless Snapshot Diffing, Visual Change Detection & 64-Bit dHash Stability
    // =========================================================================

    [Fact]
    public void V10Beta_HeadlessSnapshotDiff_DetectsVisualChangesAndConfirmsZeroPixelDriftOnRepeat()
    {
        using var vm = new MacNotesViewModel();
        vm.IsDarkMode.Value = false;
        vm.UseLiquidGlass.Value = true;

        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: false);
        MacColor initialAccent = root.Theme.AccentColor;

        using var session = MacTestSession.FromWindow(root, width: 1024f, height: 680f, dpiScale: 1f);
        session.PumpUntilIdle();

        // 1. Repeat captures of the exact same state must yield zero pixel drift and identical 64-bit dHash
        byte[] baselinePng1 = session.RenderToPngBytes();
        byte[] baselinePng2 = session.RenderToPngBytes();
        AssertValidPngHeader(baselinePng1);
        AssertValidPngHeader(baselinePng2);

        MacImageDiffResult repeatDiff = MacSnapshotAssert.ComparePngBytes(
            baselinePng1,
            baselinePng2,
            channelTolerance: 0);

        Assert.True(repeatDiff.DimensionsMatch);
        Assert.Equal(1024, repeatDiff.Width);
        Assert.Equal(680, repeatDiff.Height);
        Assert.Equal(0L, repeatDiff.DifferentPixels);
        Assert.Equal(0.0, repeatDiff.DifferentPixelRatio);
        Assert.Equal((byte)0, repeatDiff.MaxChannelDelta);
        Assert.True(repeatDiff.IsMatch(maxDifferentPixelRatio: 0.0, maxChannelDelta: 0));

        ulong baselineHash1 = MacSnapshotAssert.ComputePerceptualHash64(baselinePng1);
        ulong baselineHash2 = MacSnapshotAssert.ComputePerceptualHash64(baselinePng2);
        Assert.NotEqual(0UL, baselineHash1);
        Assert.Equal(baselineHash1, baselineHash2);
        Assert.Equal(0, MacSnapshotAssert.HammingDistance(baselineHash1, baselineHash2));

        // 2. Intentional OKLCH brand accent change must be detected with non-zero pixel differences
        vm.SetBrandAccent(MacColor.FromHex("#FF375F"));
        Assert.NotEqual(initialAccent, root.Theme.AccentColor);
        session.Layout();
        session.PumpUntilIdle();

        byte[] accentChangedPng = session.RenderToPngBytes();
        AssertValidPngHeader(accentChangedPng);

        MacImageDiffResult accentDiff = MacSnapshotAssert.ComparePngBytes(
            baselinePng1,
            accentChangedPng,
            channelTolerance: 2,
            generateDiffImage: true);

        Assert.True(accentDiff.DimensionsMatch);
        Assert.True(accentDiff.DifferentPixels > 0L, "Expected accent change to alter rendered pixels.");
        Assert.True(accentDiff.MaxChannelDelta > 20, "Expected noticeable channel delta after accent change.");
        Assert.False(accentDiff.IsMatch(maxDifferentPixelRatio: 0.0005));
        AssertValidPngHeader(accentDiff.DiffPngBytes);

        // 3. Intentional Light -> Dark theme transition must trigger a strong mismatch and stable dark dHash
        vm.IsDarkMode.Value = true;
        Assert.True(root.Theme.IsDark);
        session.Layout();
        session.PumpUntilIdle();

        byte[] darkThemePng1 = session.RenderToPngBytes();
        byte[] darkThemePng2 = session.RenderToPngBytes();
        AssertValidPngHeader(darkThemePng1);
        AssertValidPngHeader(darkThemePng2);

        MacImageDiffResult themeDiff = MacSnapshotAssert.ComparePngBytes(
            baselinePng1,
            darkThemePng1,
            channelTolerance: 2,
            generateDiffImage: true);

        Assert.True(themeDiff.DimensionsMatch);
        Assert.True(themeDiff.DifferentPixels > 0L);
        Assert.True(themeDiff.DifferentPixelRatio > 0.20);
        Assert.True(themeDiff.MaxChannelDelta >= 40);
        Assert.False(themeDiff.IsMatch());
        AssertValidPngHeader(themeDiff.DiffPngBytes);

        ulong darkHash1 = MacSnapshotAssert.ComputePerceptualHash64(darkThemePng1);
        ulong darkHash2 = MacSnapshotAssert.ComputePerceptualHash64(darkThemePng2);
        Assert.NotEqual(0UL, darkHash1);
        Assert.Equal(darkHash1, darkHash2);
        Assert.Equal(0, MacSnapshotAssert.HammingDistance(darkHash1, darkHash2));
    }

    // =========================================================================
    // 5. Global Platform, 5-TFM, 7-Package & Forbidden-Terminology Hygiene Gate
    // =========================================================================

    [Fact]
    public void V10Beta_GlobalHygiene_ZeroForbiddenTermsAcrossRepoSurface()
    {
        // 1. Supported platforms: Windows (Win32) and Linux (X11 / Wayland) only — zero macOS backend
        Assert.Equal(2, MacFrameworkInfo.SupportedPlatforms.Count);
        Assert.Contains(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "Windows"));
        Assert.Contains(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "Linux"));
        Assert.DoesNotContain(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "macOS"));
        Assert.DoesNotContain(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "Darwin"));
        Assert.DoesNotContain(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "OSX"));

        // 2. Supported target frameworks: strict 5-TFM matrix with zero netstandard
        Assert.Equal(5, MacFrameworkInfo.SupportedTargetFrameworks.Count);
        Assert.Equal(ExpectedTargetFrameworks, MacFrameworkInfo.SupportedTargetFrameworks);
        Assert.DoesNotContain(
            MacFrameworkInfo.SupportedTargetFrameworks,
            tfm => ContainsOrdinalIgnoreCase(tfm, "netstandard"));

        // 3. Official NuGet packages: exact 7-package catalog
        Assert.Equal(7, MacFrameworkInfo.OfficialPackages.Count);
        Assert.Equal(ExpectedOfficialPackages, MacFrameworkInfo.OfficialPackages);

        // 4. Repository surface hygiene: zero forbidden terminology, netstandard2.0 targets, or macOS backend claims
        string repoRoot = ResolveRepositoryRoot();

        for (int i = 0; i < RepoSurfaceHygienePaths.Length; i++)
        {
            string relPath = RepoSurfaceHygienePaths[i];
            string fullPath = ResolveRepoPath(repoRoot, relPath);
            Assert.True(File.Exists(fullPath), "Expected repository surface file at: " + fullPath);

            string content = File.ReadAllText(fullPath, Encoding.UTF8);
            Assert.False(string.IsNullOrWhiteSpace(content), "Expected non-empty repository file: " + relPath);

            for (int t = 0; t < ForbiddenRepoSurfaceTokens.Length; t++)
            {
                string token = ForbiddenRepoSurfaceTokens[t];
                Assert.False(
                    ContainsOrdinalIgnoreCase(content, token),
                    "Forbidden token '" + token + "' found in " + relPath + ".");
            }
        }
    }
}
