using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Xml;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V09;

/// <summary>
/// Comprehensive 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 verification suite for
/// <c>V0.9-RC2</c> (<c>0.9.0-rc.2</c>) covering the 6-assembly Public API &amp; Packaging Hygiene Gate,
/// <see cref="MacFrameworkInfo"/> runtime metadata, and complete <see cref="MacFluentExtensions"/> coverage.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V09RC2PublicApiAndFluentExtensionsTests : IDisposable
{
    private static readonly string[] ExpectedLibraryAssemblyNames =
    {
        "MacUI.Sharp",
        "MacUI.Sharp.Skia",
        "MacUI.Sharp.Win32",
        "MacUI.Sharp.Linux",
        "MacUI.Sharp.Desktop",
        "MacUI.Sharp.Headless"
    };

    private static readonly Assembly[] LibraryAssemblies =
    {
        typeof(MacWindowRoot).Assembly,
        typeof(SkiaSnapshotExporter).Assembly,
        typeof(Win32Native).Assembly,
        typeof(X11Native).Assembly,
        typeof(MacDesktopApp).Assembly,
        typeof(MacTestSession).Assembly
    };

    private static readonly string[] ForbiddenMacOsBackendTokens =
    {
        "AppKit",
        "Cocoa",
        "MacOS",
        "Darwin",
        "NSWindow",
        "NSView",
        "NSApplication",
        "CoreGraphics",
        "Quartz"
    };

    public V09RC2PublicApiAndFluentExtensionsTests()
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

    private static bool IsMacUISharpNamespace(string? ns)
    {
        if (string.IsNullOrEmpty(ns))
            return false;

        return string.Equals(ns, "MacUI.Sharp", StringComparison.Ordinal) ||
               ns!.StartsWith("MacUI.Sharp.", StringComparison.Ordinal);
    }

    private static bool ContainsOrdinalIgnoreCase(string? value, string token)
    {
        return !string.IsNullOrEmpty(value) &&
               value!.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // =========================================================================
    // 1. 6-Assembly Public API & Packaging Hygiene Gate (6 tests)
    // =========================================================================

    [Fact]
    public void AllSixLibraryAssemblies_ExportedPublicTypes_ResideStrictlyInMacUISharpNamespace()
    {
        Assert.Equal(ExpectedLibraryAssemblyNames.Length, LibraryAssemblies.Length);

        var actualNames = new List<string>(LibraryAssemblies.Length);
        var leakedTypes = new List<string>();

        for (int i = 0; i < LibraryAssemblies.Length; i++)
        {
            Assembly assembly = LibraryAssemblies[i];
            string assemblyName = assembly.GetName().Name ?? string.Empty;
            actualNames.Add(assemblyName);

            Type[] exportedTypes = assembly.GetExportedTypes();
            Assert.NotEmpty(exportedTypes);

            for (int j = 0; j < exportedTypes.Length; j++)
            {
                Type exported = exportedTypes[j];
                if (!IsMacUISharpNamespace(exported.Namespace))
                {
                    leakedTypes.Add(
                        assemblyName + ":" + (exported.FullName ?? exported.Name) +
                        " (Namespace='" + (exported.Namespace ?? "<global>") + "')");
                }
            }
        }

        Assert.Equal(ExpectedLibraryAssemblyNames, actualNames);
        Assert.Empty(leakedTypes);
    }

    [Fact]
    public void RawNativeInteropAndPolyfillTypes_CarryEditorBrowsableNever()
    {
        Type[] hiddenTypes =
        {
            typeof(Win32Native),
            typeof(X11Native),
            typeof(WaylandNative),
            typeof(MathHelper)
        };

        for (int i = 0; i < hiddenTypes.Length; i++)
        {
            Type type = hiddenTypes[i];
            EditorBrowsableAttribute? attribute =
                Attribute.GetCustomAttribute(type, typeof(EditorBrowsableAttribute), inherit: false)
                    as EditorBrowsableAttribute;

            Assert.NotNull(attribute);
            Assert.Equal(EditorBrowsableState.Never, attribute!.State);
        }
    }

    [Fact]
    public void AllSixLibraryAssemblies_DeclareInternalsVisibleToTests()
    {
        var missingAssemblies = new List<string>();

        for (int i = 0; i < LibraryAssemblies.Length; i++)
        {
            Assembly assembly = LibraryAssemblies[i];
            string assemblyName = assembly.GetName().Name ?? "<unknown>";
            object[] rawAttributes = assembly.GetCustomAttributes(typeof(InternalsVisibleToAttribute), inherit: false);

            bool exposesTests = false;
            for (int j = 0; j < rawAttributes.Length; j++)
            {
                if (rawAttributes[j] is InternalsVisibleToAttribute ivt &&
                    (string.Equals(ivt.AssemblyName, "MacUI.Sharp.Tests", StringComparison.Ordinal) ||
                     ivt.AssemblyName.StartsWith("MacUI.Sharp.Tests,", StringComparison.Ordinal)))
                {
                    exposesTests = true;
                    break;
                }
            }

            if (!exposesTests)
            {
                missingAssemblies.Add(assemblyName);
            }
        }

        Assert.Empty(missingAssemblies);
    }

    [Fact]
    public void GeneratedXmlDocumentationFiles_ExistAndContainCorePublicApiMembers()
    {
        string baseDirectory = AppContext.BaseDirectory;
        Assert.False(string.IsNullOrWhiteSpace(baseDirectory));

        var membersByAssembly = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        for (int i = 0; i < ExpectedLibraryAssemblyNames.Length; i++)
        {
            string assemblyName = ExpectedLibraryAssemblyNames[i];
            string xmlPath = Path.Combine(baseDirectory, assemblyName + ".xml");
            Assert.True(File.Exists(xmlPath), "Expected generated XML documentation file at: " + xmlPath);

            var document = new XmlDocument();
            document.Load(xmlPath);

            XmlElement? root = document.DocumentElement;
            Assert.NotNull(root);
            Assert.Equal("doc", root!.Name);

            XmlNode? membersNode = root.SelectSingleNode("members");
            Assert.NotNull(membersNode);

            XmlNodeList? memberNodes = membersNode!.SelectNodes("member");
            Assert.NotNull(memberNodes);

            var memberMap = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int j = 0; j < memberNodes!.Count; j++)
            {
                XmlNode? node = memberNodes[j];
                string? name = node?.Attributes?["name"]?.Value;
                if (!string.IsNullOrEmpty(name))
                {
                    memberMap[name!] = (node!.InnerText ?? string.Empty).Trim();
                }
            }

            Assert.NotEmpty(memberMap);
            membersByAssembly[assemblyName] = memberMap;
        }

        (string AssemblyName, string MemberId)[] requiredCoreEntries =
        {
            ("MacUI.Sharp", "T:MacUI.Sharp.Controls.MacWindowRoot"),
            ("MacUI.Sharp", "T:MacUI.Sharp.Diagnostics.MacDevToolsOverlay"),
            ("MacUI.Sharp", "T:MacUI.Sharp.Diagnostics.MacFrameworkInfo"),
            ("MacUI.Sharp.Headless", "T:MacUI.Sharp.Headless.MacTestSession"),
            ("MacUI.Sharp.Desktop", "T:MacUI.Sharp.Desktop.MacDesktopApp"),
            ("MacUI.Sharp.Skia", "T:MacUI.Sharp.Skia.SkiaSnapshotExporter")
        };

        for (int i = 0; i < requiredCoreEntries.Length; i++)
        {
            (string assemblyName, string memberId) = requiredCoreEntries[i];
            Dictionary<string, string> memberMap = membersByAssembly[assemblyName];
            Assert.True(
                memberMap.TryGetValue(memberId, out string? summaryText),
                "Missing XML documentation entry '" + memberId + "' in " + assemblyName + ".xml.");
            Assert.NotNull(summaryText);
            Assert.False(string.IsNullOrWhiteSpace(summaryText!));
        }
    }

    [Fact]
    public void AllSixLibraryAssemblies_HaveZeroNetStandardReferences_AndZeroMacOsBackendTypes()
    {
        var netStandardViolations = new List<string>();
        var macOsBackendViolations = new List<string>();

        for (int i = 0; i < LibraryAssemblies.Length; i++)
        {
            Assembly assembly = LibraryAssemblies[i];
            string assemblyName = assembly.GetName().Name ?? "<unknown>";

            AssemblyName[] referenced = assembly.GetReferencedAssemblies();
            for (int j = 0; j < referenced.Length; j++)
            {
                string? refName = referenced[j].Name;
                if (ContainsOrdinalIgnoreCase(refName, "netstandard"))
                {
                    netStandardViolations.Add(assemblyName + " -> " + refName);
                }
            }

            Type[] exportedTypes = assembly.GetExportedTypes();
            for (int j = 0; j < exportedTypes.Length; j++)
            {
                Type exported = exportedTypes[j];
                string typeName = exported.Name;
                string? ns = exported.Namespace;

                for (int k = 0; k < ForbiddenMacOsBackendTokens.Length; k++)
                {
                    string token = ForbiddenMacOsBackendTokens[k];
                    if (ContainsOrdinalIgnoreCase(typeName, token) || ContainsOrdinalIgnoreCase(ns, token))
                    {
                        macOsBackendViolations.Add(assemblyName + ":" + (exported.FullName ?? typeName) + " (matched '" + token + "')");
                        break;
                    }
                }
            }
        }

        Assert.Empty(netStandardViolations);
        Assert.Empty(macOsBackendViolations);

        string[] desktopPlatforms = Enum.GetNames(typeof(DesktopPlatform));
        Assert.Contains("Windows", desktopPlatforms);
        Assert.Contains("Linux", desktopPlatforms);
        Assert.DoesNotContain("MacOS", desktopPlatforms);
        Assert.DoesNotContain("OSX", desktopPlatforms);
        Assert.DoesNotContain("Darwin", desktopPlatforms);
    }

    [Fact]
    public void MacFrameworkInfo_Metadata_AndDiagnosticBanner_MatchReleaseContract()
    {
        Assert.Equal("MacUI.Sharp", MacFrameworkInfo.Name);
        Assert.False(string.IsNullOrWhiteSpace(MacFrameworkInfo.Version));
        Assert.DoesNotContain("+", MacFrameworkInfo.Version, StringComparison.Ordinal);

        Assert.Equal(
            new[] { "net48", "net8.0", "net9.0", "net10.0", "net11.0" },
            MacFrameworkInfo.SupportedTargetFrameworks);
        Assert.DoesNotContain("netstandard2.0", MacFrameworkInfo.SupportedTargetFrameworks);

        Assert.Equal(2, MacFrameworkInfo.SupportedPlatforms.Count);
        Assert.Contains(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "Windows"));
        Assert.Contains(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "Linux"));
        Assert.DoesNotContain(MacFrameworkInfo.SupportedPlatforms, p => ContainsOrdinalIgnoreCase(p, "macOS"));

        Assert.Equal(7, MacFrameworkInfo.OfficialPackages.Count);
        Assert.Equal(
            new[]
            {
                "MacUI.Sharp",
                "MacUI.Sharp.Skia",
                "MacUI.Sharp.Win32",
                "MacUI.Sharp.Linux",
                "MacUI.Sharp.Desktop",
                "MacUI.Sharp.Headless",
                "MacUI.Sharp.Templates"
            },
            MacFrameworkInfo.OfficialPackages);

        Assert.False(string.IsNullOrWhiteSpace(MacFrameworkInfo.ProjectUrl));
        Assert.False(string.IsNullOrWhiteSpace(MacFrameworkInfo.RepositoryUrl));
        Assert.False(string.IsNullOrWhiteSpace(MacFrameworkInfo.DefaultVisualStyleSummary));
        Assert.False(string.IsNullOrWhiteSpace(MacFrameworkInfo.RenderingApiSummary));

        string banner = MacFrameworkInfo.FormatDiagnosticBanner();
        Assert.False(string.IsNullOrWhiteSpace(banner));
        Assert.DoesNotContain("\r", banner, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", banner, StringComparison.Ordinal);
        Assert.Contains(MacFrameworkInfo.Name, banner, StringComparison.Ordinal);
        Assert.Contains(MacFrameworkInfo.Version, banner, StringComparison.Ordinal);
        Assert.Contains(MacFrameworkInfo.DefaultVisualStyleSummary, banner, StringComparison.Ordinal);
        Assert.Contains(MacFrameworkInfo.RenderingApiSummary, banner, StringComparison.Ordinal);
    }

    // =========================================================================
    // 2. Complete MacFluentExtensions Coverage (12 tests)
    // =========================================================================

    [Fact]
    public void MacFluentExtensions_CoreElement_AccessibilityTooltipClassStyleSheetAndOpacity()
    {
        var button = new MacPushButton("Deploy", MacButtonVariant.Primary);

        MacPushButton chained = button
            .WithAutomationId("toolbar.deploy")
            .WithLiveRegion("polite")
            .WithTooltip("Deploy current build", "Ctrl+Shift+D", MacTooltipPlacement.Top)
            .WithClass("primary-cta", "elevated", "", "   ")
            .WithOpacity(0.75f);

        Assert.Same(button, chained);
        Assert.Equal("toolbar.deploy", button.AutomationId);
        Assert.Equal("polite", button.AccessibilityLiveRegion);
        Assert.Equal("Deploy current build", button.Tooltip);
        Assert.Equal("Ctrl+Shift+D", button.TooltipShortcut);
        Assert.Equal(MacTooltipPlacement.Top, button.TooltipPlacement);
        Assert.True(button.HasClass("primary-cta"));
        Assert.True(button.HasClass("elevated"));
        Assert.Equal(2, button.Classes.Count);
        Assert.Equal(0.75f, button.Opacity);

        // Verify opacity clamping and default tooltip placement overload.
        button.WithOpacity(2.5f);
        Assert.Equal(1f, button.Opacity);
        button.WithOpacity(-0.25f);
        Assert.Equal(0f, button.Opacity);
        button.WithTooltip("Simple tip");
        Assert.Equal("Simple tip", button.Tooltip);
        Assert.Null(button.TooltipShortcut);
        Assert.Equal(MacTooltipPlacement.Auto, button.TooltipPlacement);

        // Verify WithStyleSheet attaches stylesheet and immediately evaluates subtree rules.
        var styledChild = new MacLabel("Subtree Target").WithClass("dimmed-copy");
        var styleSheet = new MacStyleSheet()
            .Add(MacStyle.ForClass("dimmed-copy").Set<MacLabel>(l => l.Opacity = 0.6f));

        var container = new MacStackPanel(MacOrientation.Vertical, 8f).Add(styledChild);
        MacStackPanel returnedContainer = container.WithStyleSheet(styleSheet);

        Assert.Same(container, returnedContainer);
        Assert.Same(styleSheet, container.StyleSheet);
        Assert.Equal(0.6f, styledChild.Opacity);

        container.WithStyleSheet(null);
        Assert.Null(container.StyleSheet);
    }

    [Fact]
    public void MacFluentExtensions_CoreElement_WithEventHandler_WithKeyBinding_AndWithKeyChord()
    {
        var button = new MacPushButton("Run");
        MacElement? capturedSender = null;
        MacRoutedEventArgs? capturedArgs = null;
        int normalInvocations = 0;
        int handledTooInvocations = 0;

        MacPushButton chained = button
            .WithEventHandler(MacRoutedEvents.Click, (sender, args) =>
            {
                capturedSender = sender;
                capturedArgs = args;
                normalInvocations++;
                args.Handled = true;
            })
            .WithEventHandler(MacRoutedEvents.Click, (_, _) =>
            {
                handledTooInvocations++;
            }, handledEventsToo: true);

        Assert.Same(button, chained);

        var clickArgs = new MacRoutedEventArgs(MacRoutedEvents.Click, button);
        button.RaiseEvent(clickArgs);

        Assert.Same(button, capturedSender);
        Assert.Same(clickArgs, capturedArgs);
        Assert.Equal(1, normalInvocations);
        Assert.Equal(1, handledTooInvocations);

        // Verify both WithKeyBinding overloads and both WithKeyChord overloads.
        string? commandParamReceived = null;
        var parameterizedCommand = new MacRelayCommand<string>(p => commandParamReceived = p);
        int actionBindingCount = 0;
        bool canRunActionBinding = true;

        string? chordParamReceived = null;
        var chordCommand = new MacRelayCommand<string>(p => chordParamReceived = p);
        int chordActionCount = 0;

        var saveGesture = new MacKeyGesture(MacKey.S, MacKeyModifiers.Control);
        var refreshGesture = new MacKeyGesture(MacKey.R, MacKeyModifiers.Control);
        MacKeyChord commentChord = MacKeyChord.Parse("Ctrl+K, Ctrl+C");
        MacKeyChord uncommentChord = MacKeyChord.Parse("Ctrl+K, Ctrl+U");

        button
            .WithKeyBinding(saveGesture, parameterizedCommand, "doc-save")
            .WithKeyBinding(refreshGesture, () => actionBindingCount++, () => canRunActionBinding)
            .WithKeyChord(commentChord, chordCommand, "comment-lines")
            .WithKeyChord(uncommentChord, () => chordActionCount++, () => true);

        Assert.Equal(4, button.InputBindings.Count);

        MacKeyBinding firstBinding = Assert.IsType<MacKeyBinding>(button.InputBindings[0]);
        Assert.Equal(saveGesture, firstBinding.Chord.First);
        Assert.False(firstBinding.Chord.IsTwoStep);
        Assert.Same(parameterizedCommand, firstBinding.Command);
        Assert.Equal("doc-save", firstBinding.CommandParameter);

        MacKeyBinding thirdBinding = Assert.IsType<MacKeyBinding>(button.InputBindings[2]);
        Assert.Equal(commentChord, thirdBinding.Chord);
        Assert.True(thirdBinding.Chord.IsTwoStep);
        Assert.Same(chordCommand, thirdBinding.Command);
        Assert.Equal("comment-lines", thirdBinding.CommandParameter);

        // Route real key events through MacChordGestureRouter to verify end-to-end execution.
        var router = new MacChordGestureRouter();

        Assert.True(router.ProcessKeyDown(new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control), button.InputBindings, nowSeconds: 1.0));
        Assert.Equal("doc-save", commandParamReceived);

        Assert.True(router.ProcessKeyDown(new MacKeyEventArgs(MacKey.R, MacKeyModifiers.Control), button.InputBindings, nowSeconds: 2.0));
        Assert.Equal(1, actionBindingCount);

        canRunActionBinding = false;
        Assert.False(router.ProcessKeyDown(new MacKeyEventArgs(MacKey.R, MacKeyModifiers.Control), button.InputBindings, nowSeconds: 3.0));
        Assert.Equal(1, actionBindingCount);

        Assert.True(router.ProcessKeyDown(new MacKeyEventArgs(MacKey.K, MacKeyModifiers.Control), button.InputBindings, nowSeconds: 4.0));
        Assert.True(router.HasPendingChord);
        Assert.True(router.ProcessKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control), button.InputBindings, nowSeconds: 4.2));
        Assert.False(router.HasPendingChord);
        Assert.Equal("comment-lines", chordParamReceived);

        Assert.True(router.ProcessKeyDown(new MacKeyEventArgs(MacKey.K, MacKeyModifiers.Control), button.InputBindings, nowSeconds: 5.0));
        Assert.True(router.ProcessKeyDown(new MacKeyEventArgs(MacKey.U, MacKeyModifiers.Control), button.InputBindings, nowSeconds: 5.1));
        Assert.Equal(1, chordActionCount);
    }

    [Fact]
    public void MacFluentExtensions_MacCanvas_AtLeft_AtTop_AtRight_AtBottom_AtPosition_AndWithZIndex()
    {
        var pinned = new MacLabel("Pinned")
            .AtLeft(14f)
            .AtTop(22f)
            .AtRight(30f)
            .AtBottom(44f)
            .WithZIndex(5);

        Assert.Equal(14f, MacCanvas.GetLeft(pinned));
        Assert.Equal(22f, MacCanvas.GetTop(pinned));
        Assert.Equal(30f, MacCanvas.GetRight(pinned));
        Assert.Equal(44f, MacCanvas.GetBottom(pinned));
        Assert.Equal(5, pinned.ZIndex);
        Assert.Equal(5, MacCanvas.GetZIndex(pinned));

        var badge = new MacPushButton("Badge")
            .AtPosition(120f, 84f)
            .WithSize(110f, 32f)
            .WithZIndex(12);

        Assert.Equal(120f, MacCanvas.GetLeft(badge));
        Assert.Equal(84f, MacCanvas.GetTop(badge));
        Assert.Equal(12, badge.ZIndex);
        Assert.Equal(12, MacCanvas.GetZIndex(badge));

        var canvas = new MacCanvas()
            .Add(pinned)
            .Add(badge);

        using var session = MacTestSession.Create(canvas, width: 600f, height: 400f);
        session.RenderToRecordingCanvas();

        Assert.Equal(canvas.Bounds.X + 120f, badge.Bounds.X);
        Assert.Equal(canvas.Bounds.Y + 84f, badge.Bounds.Y);
        Assert.Equal(110f, badge.Bounds.Width);
        Assert.Equal(32f, badge.Bounds.Height);
    }

    [Fact]
    public void MacFluentExtensions_MacGrid_InGridCell_ImmediateAndDeferred_AndMacGridSplitter()
    {
        var grid = new MacGrid()
            .AddColumn(MacGridLength.Star(1f))
            .AddColumn(MacGridLength.Pixels(6f))
            .AddColumn(MacGridLength.Star(2f))
            .AddColumn(MacGridLength.Star(1f))
            .AddRow(MacGridLength.Star(1f))
            .AddRow(MacGridLength.Star(1f))
            .AddRow(MacGridLength.Star(1f));

        // 1. Immediate placement when child is already parented to MacGrid.
        var immediateChild = new MacLabel("Immediate");
        grid.Add(immediateChild);
        MacLabel immediateChained = immediateChild.InGridCell(row: 1, column: 2, rowSpan: 2, columnSpan: 2);

        Assert.Same(immediateChild, immediateChained);
        Assert.Equal(1, grid.GetRow(immediateChild));
        Assert.Equal(2, grid.GetColumn(immediateChild));
        Assert.Equal(2, grid.GetRowSpan(immediateChild));
        Assert.Equal(2, grid.GetColumnSpan(immediateChild));

        // 2. Deferred placement configured BEFORE adding to MacGrid, resolved on AttachedToVisualTree.
        var deferredChild = new MacLabel("Deferred")
            .InGridCell(row: 2, column: 0, rowSpan: 1, columnSpan: 3);
        grid.Add(deferredChild);

        // 3. Negative/zero coordinates clamp safely to row >= 0, column >= 0, span >= 1.
        var clampedChild = new MacLabel("Clamped");
        grid.Add(clampedChild);
        clampedChild.InGridCell(row: -4, column: -2, rowSpan: 0, columnSpan: -3);
        Assert.Equal(0, grid.GetRow(clampedChild));
        Assert.Equal(0, grid.GetColumn(clampedChild));
        Assert.Equal(1, grid.GetRowSpan(clampedChild));
        Assert.Equal(1, grid.GetColumnSpan(clampedChild));

        // 4. MacGridSplitter fluent configuration.
        var splitter = new MacGridSplitter();
        MacGridSplitter chainedSplitter = splitter
            .WithSplitterDirection(MacGridResizeDirection.Rows)
            .WithKeyboardIncrement(24f);

        Assert.Same(splitter, chainedSplitter);
        Assert.Equal(MacGridResizeDirection.Rows, splitter.ResizeDirection);
        Assert.Equal(24f, splitter.KeyboardIncrement);

        splitter.WithSplitterDirection(MacGridResizeDirection.Columns).InGridCell(row: 0, column: 1, rowSpan: 3);
        Assert.Equal(MacGridResizeDirection.Columns, splitter.ResizeDirection);
        grid.Add(splitter);

        using var session = MacTestSession.Create(grid, width: 640f, height: 360f);
        session.RenderToRecordingCanvas();

        Assert.Equal(2, grid.GetRow(deferredChild));
        Assert.Equal(0, grid.GetColumn(deferredChild));
        Assert.Equal(1, grid.GetRowSpan(deferredChild));
        Assert.Equal(3, grid.GetColumnSpan(deferredChild));
        Assert.Equal(0, grid.GetRow(splitter));
        Assert.Equal(1, grid.GetColumn(splitter));
        Assert.Equal(3, grid.GetRowSpan(splitter));
    }

    [Fact]
    public void MacFluentExtensions_MacRichTextBlock_WithFormattedText_AndWithAllowSelection()
    {
        var formatted = new MacFormattedText()
            .Append("MacUI.Sharp ", weight: MacFontWeight.Bold)
            .Append("V0.9-RC2");

        var richText = new MacRichTextBlock();
        MacRichTextBlock chained = richText
            .WithFormattedText(formatted)
            .WithAllowSelection(false);

        Assert.Same(richText, chained);
        Assert.Same(formatted, richText.FormattedText);
        Assert.Equal("MacUI.Sharp V0.9-RC2", richText.FormattedText.PlainText);
        Assert.False(richText.IsSelectable);

        richText.WithAllowSelection();
        Assert.True(richText.IsSelectable);

        richText.WithFormattedText(null);
        Assert.NotNull(richText.FormattedText);
        Assert.True(richText.FormattedText.IsEmpty);
    }

    [Fact]
    public void MacFluentExtensions_MacDrawingSurface_WithRenderCallback_AndWithAnimatedRenderCallback()
    {
        int drawCount = 0;
        MacRect lastDrawnBounds = MacRect.Empty;
        Action<IMacCanvas, MacRect> renderCallback = (canvas, bounds) =>
        {
            drawCount++;
            lastDrawnBounds = bounds;
            canvas.DrawRect(bounds, new MacSolidBrush(MacColor.FromHex("#007AFF")));
        };

        var surface = new MacDrawingSurface().WithSize(200f, 120f);
        MacDrawingSurface chained = surface.WithRenderCallback(renderCallback);

        Assert.Same(surface, chained);
        Assert.Same(renderCallback, surface.OnDraw);

        using (var session = MacTestSession.Create(surface, width: 320f, height: 200f))
        {
            session.RenderToRecordingCanvas();
        }

        Assert.Equal(1, drawCount);
        Assert.False(lastDrawnBounds.IsEmpty);

        Action<IMacCanvas, MacRect, double> animatedCallback = (_, _, _) => { };
        surface.WithAnimatedRenderCallback(animatedCallback, isAnimating: true);
        Assert.Same(animatedCallback, surface.OnAnimatedDraw);
        Assert.True(surface.IsAnimating);

        surface.WithAnimatedRenderCallback(animatedCallback, isAnimating: false);
        Assert.Same(animatedCallback, surface.OnAnimatedDraw);
        Assert.False(surface.IsAnimating);

        surface.WithRenderCallback(null).WithAnimatedRenderCallback(null);
        Assert.Null(surface.OnDraw);
        Assert.Null(surface.OnAnimatedDraw);
        Assert.False(surface.IsAnimating);
    }

    [Fact]
    public void MacFluentExtensions_MacWebView_WithSource_WithHtml_WithAddressChrome_AndWithZoomFactor()
    {
        using var webView = new MacWebView();

        var initialUri = new Uri("https://xiaobai-lethe.github.io/MacUI.Sharp/");
        MacWebView chained = webView
            .WithSource(initialUri)
            .WithAddressChrome(false)
            .WithZoomFactor(1.75);

        Assert.Same(webView, chained);
        Assert.Equal(initialUri, webView.Source);
        Assert.False(webView.ShowAddressChrome);
        Assert.Equal(1.75, webView.ZoomFactor);

        // String overload navigation + whitespace clear.
        webView.WithSource("https://example.com/macui");
        Assert.Equal(new Uri("https://example.com/macui"), webView.Source);

        webView.WithSource("   ");
        Assert.Null(webView.Source);

        // Inline HTML navigation with optional base URI.
        var baseUri = new Uri("https://docs.macui.test/");
        webView.WithHtml("<h1>Hello MacUI.Sharp</h1>", baseUri);
        Assert.Equal("<h1>Hello MacUI.Sharp</h1>", webView.HtmlContent);
        Assert.Equal(baseUri, webView.Source);

        // Default ShowAddressChrome=true + ZoomFactor clamping [0.25 .. 5.0].
        webView.WithAddressChrome().WithZoomFactor(9.5);
        Assert.True(webView.ShowAddressChrome);
        Assert.Equal(5.0, webView.ZoomFactor);

        webView.WithZoomFactor(0.05);
        Assert.Equal(0.25, webView.ZoomFactor);

        webView.WithSource((Uri?)null);
        Assert.Null(webView.Source);
    }

    [Fact]
    public void MacFluentExtensions_MacDateTimePicker_WithSelectedDateTime_Range_Format_AndClearable()
    {
        var min = new DateTime(2026, 1, 1, 8, 0, 0);
        var max = new DateTime(2026, 12, 31, 20, 0, 0);
        var selected = new DateTime(2026, 6, 15, 14, 30, 45);

        var picker = new MacDateTimePicker();
        MacDateTimePicker chained = picker
            .WithDateTimeRange(min, max)
            .WithSelectedDateTime(selected)
            .WithDateTimeFormat("yyyy/MM/dd hh:mm:ss tt", use24Hour: false, showSeconds: true)
            .WithClearable(false);

        Assert.Same(picker, chained);
        Assert.Equal(min, picker.MinDateTime);
        Assert.Equal(max, picker.MaxDateTime);
        Assert.Equal(selected, picker.SelectedDateTime);
        Assert.Equal("yyyy/MM/dd hh:mm:ss tt", picker.Format);
        Assert.False(picker.Use24HourFormat);
        Assert.True(picker.ShowSeconds);
        Assert.False(picker.IsClearable);

        // Advancing range strictly above previous MaxDateTime should update cleanly without ordering inversion.
        var nextMin = new DateTime(2027, 2, 1, 0, 0, 0);
        var nextMax = new DateTime(2027, 8, 1, 0, 0, 0);
        picker.WithDateTimeRange(nextMin, nextMax);
        Assert.Equal(nextMin, picker.MinDateTime);
        Assert.Equal(nextMax, picker.MaxDateTime);
        Assert.Equal(nextMin, picker.SelectedDateTime);

        picker.WithClearable().WithSelectedDateTime(null);
        Assert.True(picker.IsClearable);
        Assert.Null(picker.SelectedDateTime);
    }

    [Fact]
    public void MacFluentExtensions_MacTabStrip_WithShowAddButton_AllowTabReorder_AndAllowTearOff()
    {
        var tabStrip = new MacTabStrip();

        MacTabStrip chained = tabStrip
            .WithShowAddButton(true)
            .WithAllowTabReorder(false)
            .WithAllowTearOff(true);

        Assert.Same(tabStrip, chained);
        Assert.True(tabStrip.ShowAddButton);
        Assert.False(tabStrip.AllowTabReorder);
        Assert.True(tabStrip.AllowTearOff);

        tabStrip
            .WithShowAddButton(false)
            .WithAllowTabReorder()
            .WithAllowTearOff(false);

        Assert.False(tabStrip.ShowAddButton);
        Assert.True(tabStrip.AllowTabReorder);
        Assert.False(tabStrip.AllowTearOff);
    }

    [Fact]
    public void MacFluentExtensions_MacCollectionView_AndMacDataGrid_FluentBuilders()
    {
        var collectionView = new MacCollectionView();
        MacCollectionView chainedCollection = collectionView
            .WithItemSize(220f, 150f)
            .WithGridSpacing(16f, 20f)
            .WithFixedColumns(4);

        Assert.Same(collectionView, chainedCollection);
        Assert.Equal(220f, collectionView.ItemWidth);
        Assert.Equal(150f, collectionView.ItemHeight);
        Assert.Equal(16f, collectionView.ColumnSpacing);
        Assert.Equal(20f, collectionView.RowSpacing);
        Assert.Equal(4, collectionView.FixedColumnCount);

        collectionView.WithFixedColumns(null);
        Assert.Null(collectionView.FixedColumnCount);

        var rowMenu = new MacContextMenu();
        var dataGrid = new MacDataGrid();
        MacDataGrid chainedGrid = dataGrid
            .WithAllowColumnReorder(true)
            .WithRowContextMenu(rowMenu)
            .WithSelectionMode(MacSelectionMode.Multiple);

        Assert.Same(dataGrid, chainedGrid);
        Assert.True(dataGrid.AllowColumnReorder);
        Assert.Same(rowMenu, dataGrid.RowContextMenu);
        Assert.Equal(MacSelectionMode.Multiple, dataGrid.Selection.SelectionMode);

        dataGrid
            .WithAllowColumnReorder(false)
            .WithRowContextMenu(null)
            .WithSelectionMode(MacSelectionMode.Single);

        Assert.False(dataGrid.AllowColumnReorder);
        Assert.Null(dataGrid.RowContextMenu);
        Assert.Equal(MacSelectionMode.Single, dataGrid.Selection.SelectionMode);
    }

    [Fact]
    public void MacFluentExtensions_MacChart_WithChartType_SecondaryYAxis_ZoomAndPan_AndGaugeRange()
    {
        var chart = new MacChart("Telemetry");

        MacChart chained = chart
            .WithChartType(MacChartType.Line)
            .WithSecondaryYAxis(show: true, title: "Latency (ms)")
            .WithZoomAndPan(true);

        Assert.Same(chart, chained);
        Assert.Equal(MacChartType.Line, chart.ChartType);
        Assert.True(chart.ShowSecondaryYAxis);
        Assert.Equal("Latency (ms)", chart.SecondaryYAxisTitle);
        Assert.True(chart.AllowZoomAndPan);

        chart
            .WithChartType(MacChartType.Gauge)
            .WithGaugeRange(min: 10d, max: 200d, target: 150d, unit: "RPM")
            .WithSecondaryYAxis(show: false)
            .WithZoomAndPan(false);

        Assert.Equal(MacChartType.Gauge, chart.ChartType);
        Assert.Equal(10d, chart.GaugeMin);
        Assert.Equal(200d, chart.GaugeMax);
        Assert.Equal(150d, chart.GaugeTarget);
        Assert.Equal("RPM", chart.GaugeUnit);
        Assert.False(chart.ShowSecondaryYAxis);
        Assert.Null(chart.SecondaryYAxisTitle);
        Assert.False(chart.AllowZoomAndPan);
    }

    [Fact]
    public void MacFluentExtensions_Inputs_Form_WindowRoot_AndNullArgumentGuards()
    {
        // MacTextField
        var textField = new MacTextField("Secret") { IsPassword = true };
        MacTextField chainedField = textField
            .WithPasswordReveal(show: true, hideOnBlur: false)
            .WithClearButton(true)
            .WithMaxLength(64);

        Assert.Same(textField, chainedField);
        Assert.True(textField.ShowPasswordRevealButton);
        Assert.False(textField.HidePasswordOnBlur);
        Assert.True(textField.ShowClearButton);
        Assert.Equal(64, textField.MaxLength);

        textField.WithPasswordReveal(show: false, hideOnBlur: true).WithClearButton(false).WithMaxLength(0);
        Assert.False(textField.ShowPasswordRevealButton);
        Assert.True(textField.HidePasswordOnBlur);
        Assert.False(textField.ShowClearButton);
        Assert.Equal(0, textField.MaxLength);

        // MacCodeEditor & MacTextArea
        var codeEditor = new MacCodeEditor();
        MacCodeEditor chainedEditor = codeEditor.WithWordWrap(true).WithTabSize(2);
        Assert.Same(codeEditor, chainedEditor);
        Assert.True(codeEditor.WordWrap);
        Assert.Equal(2, codeEditor.TabSize);

        codeEditor.WithWordWrap(false).WithTabSize(8);
        Assert.False(codeEditor.WordWrap);
        Assert.Equal(8, codeEditor.TabSize);

        var textArea = new MacTextArea("Notes");
        MacTextArea chainedArea = textArea.WithWordWrap(false).WithTabSize(6);
        Assert.Same(textArea, chainedArea);
        Assert.False(textArea.WordWrap);
        Assert.Equal(6, textArea.TabSize);

        textArea.WithWordWrap(true).WithTabSize(4);
        Assert.True(textArea.WordWrap);
        Assert.Equal(4, textArea.TabSize);

        // MacForm
        var form = new MacForm();
        MacForm chainedForm = form
            .WithFormLayout(MacFormLayoutMode.Horizontal, labelWidth: 160f, labelGap: 18f)
            .WithSubmitOnEnter(false);

        Assert.Same(form, chainedForm);
        Assert.Equal(MacFormLayoutMode.Horizontal, form.LayoutMode);
        Assert.Equal(160f, form.LabelWidth);
        Assert.Equal(18f, form.LabelGap);
        Assert.False(form.SubmitOnEnter);

        form.WithFormLayout(MacFormLayoutMode.Vertical).WithSubmitOnEnter();
        Assert.Equal(MacFormLayoutMode.Vertical, form.LayoutMode);
        Assert.Equal(120f, form.LabelWidth);
        Assert.Equal(12f, form.LabelGap);
        Assert.True(form.SubmitOnEnter);

        // MacWindowRoot (WithDevTools & WithCustomTheme)
        var root = new MacWindowRoot();
        MacColor brandTeal = MacColor.FromHex("#00C2A8");
        MacWindowRoot chainedRoot = root
            .WithDevTools(MacKey.F11, options =>
            {
                options.ShowPerformanceHud = true;
                options.DockPosition = MacDevToolsDockPosition.Bottom;
                options.PanelWidth = 340f;
            })
            .WithCustomTheme(brandTeal, MacThemeMode.Dark, MacVisualStyle.Classic);

        Assert.Same(root, chainedRoot);
        Assert.NotNull(root.DevToolsOverlay);
        Assert.Equal(MacKey.F11, root.DevToolsOverlay!.Options.ToggleKey);
        Assert.True(root.DevToolsOverlay.ShowPerformanceHud);
        Assert.Equal(MacDevToolsDockPosition.Bottom, root.DevToolsOverlay.Options.DockPosition);
        Assert.Equal(340f, root.DevToolsOverlay.Options.PanelWidth);
        Assert.True(root.Theme.HasCustomAccent);
        Assert.Equal(brandTeal, root.Theme.AccentColor);
        Assert.Equal(brandTeal, root.Theme.CustomAccentSeed);
        Assert.Equal(MacThemeMode.Dark, root.Theme.Mode);
        Assert.Equal(MacVisualStyle.Classic, root.Theme.Style);

        MacColor brandCoral = MacColor.FromHex("#FF5A36");
        root.WithCustomTheme(brandCoral);
        Assert.Equal(brandCoral, root.Theme.AccentColor);
        Assert.Equal(MacThemeMode.Light, root.Theme.Mode);
        Assert.Equal(MacVisualStyle.LiquidGlass, root.Theme.Style);

        // Null-argument guards across fluent builders.
        MacLabel nullLabel = null!;
        ICommand dummyCommand = new MacRelayCommand(() => { });
        var dummyGesture = new MacKeyGesture(MacKey.S, MacKeyModifiers.Control);
        MacKeyChord dummyChord = MacKeyChord.Parse("Ctrl+K, Ctrl+C");

        Assert.Throws<ArgumentNullException>(() => nullLabel.WithAutomationId("id"));
        Assert.Throws<ArgumentNullException>(() => nullLabel.WithLiveRegion("polite"));
        Assert.Throws<ArgumentNullException>(() => nullLabel.WithTooltip("tip"));
        Assert.Throws<ArgumentNullException>(() => nullLabel.WithClass("c"));
        Assert.Throws<ArgumentNullException>(() => nullLabel.WithStyleSheet(null));
        Assert.Throws<ArgumentNullException>(() => nullLabel.WithEventHandler(MacRoutedEvents.Click, (_, _) => { }));
        Assert.Throws<ArgumentNullException>(() => nullLabel.WithKeyBinding(dummyGesture, dummyCommand));
        Assert.Throws<ArgumentNullException>(() => nullLabel.WithKeyChord(dummyChord, dummyCommand));
        Assert.Throws<ArgumentNullException>(() => nullLabel.AtPosition(0f, 0f));
        Assert.Throws<ArgumentNullException>(() => nullLabel.InGridCell(0, 0));
        Assert.Throws<ArgumentNullException>(() => ((MacGridSplitter)null!).WithSplitterDirection(MacGridResizeDirection.Columns));
        Assert.Throws<ArgumentNullException>(() => ((MacRichTextBlock)null!).WithFormattedText(null));
        Assert.Throws<ArgumentNullException>(() => ((MacDrawingSurface)null!).WithRenderCallback(null));
        Assert.Throws<ArgumentNullException>(() => ((MacWebView)null!).WithSource((Uri?)null));
        Assert.Throws<ArgumentNullException>(() => ((MacDateTimePicker)null!).WithClearable());
        Assert.Throws<ArgumentNullException>(() => ((MacTabStrip)null!).WithShowAddButton());
        Assert.Throws<ArgumentNullException>(() => ((MacCollectionView)null!).WithItemSize(100f, 100f));
        Assert.Throws<ArgumentNullException>(() => ((MacDataGrid)null!).WithAllowColumnReorder());
        Assert.Throws<ArgumentNullException>(() => ((MacChart)null!).WithChartType(MacChartType.Line));
        Assert.Throws<ArgumentNullException>(() => ((MacTextField)null!).WithPasswordReveal());
        Assert.Throws<ArgumentNullException>(() => ((MacCodeEditor)null!).WithWordWrap());
        Assert.Throws<ArgumentNullException>(() => ((MacTextArea)null!).WithWordWrap());
        Assert.Throws<ArgumentNullException>(() => ((MacForm)null!).WithSubmitOnEnter());
        Assert.Throws<ArgumentNullException>(() => ((MacWindowRoot)null!).WithDevTools());
        Assert.Throws<ArgumentNullException>(() => ((MacWindowRoot)null!).WithCustomTheme(brandTeal));
    }
}
