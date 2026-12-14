using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V05;

/// <summary>
/// Series 0.5 freeze and <c>MacUI.Sharp.Desktop</c> end-to-end integration test suite for V0.5-RC4
/// across all 5 target frameworks (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>).
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V05RC4FreezeAndDesktopTests : IDisposable
{
    public V05RC4FreezeAndDesktopTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
    }

    // -------------------------------------------------------------------------
    // 1. MacDesktopApp Full Headless Pipeline -> Retina PNG Snapshot
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDesktopApp_FullHeadlessPipeline_RendersValidRetinaPng()
    {
        // Verify the AOT-safe built-in icon catalog meets the Series 0.5 freeze inventory (>= 340 icons).
        Assert.True(
            MacIconCatalog.All.Count >= 340,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected MacIconCatalog to expose >= 340 built-in icons, got {0}.",
                MacIconCatalog.All.Count));
        Assert.True(MacIconCatalog.TryParse("Rocket", out MacIconGlyph rocketGlyph));
        Assert.NotEmpty(MacIconCatalog.Search("spark"));

        // Build a complete form with validation.
        var releaseField = new MacTextField("Release version")
        {
            Text = "0.5.0-rc.4",
            Height = 30f
        };
        var aotCheck = new MacCheckBox("NativeAOT & Trimming Verified", isChecked: true);
        var submitButton = new MacPushButton("Freeze Series 0.5", MacButtonVariant.Primary)
        {
            Icon = rocketGlyph,
            Width = 172f,
            Height = 32f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left
        };

        var form = new MacForm(10f)
            .AddField("Release Tag", releaseField, required: true, hint: "SemVer package tag")
            .AddField("Verification", aotCheck, required: true)
            .BindSubmitButton(submitButton);
        form.AddChild(submitButton);

        MacValidationResult formValidation = form.ValidateAll();
        Assert.True(formValidation.IsValid);

        // Icon strip showcasing built-in catalog entries.
        var iconStrip = new MacStackPanel(MacOrientation.Horizontal, 8f);
        int previewIconCount = Math.Min(6, MacIconCatalog.All.Count);
        for (int i = 0; i < previewIconCount; i++)
        {
            MacIconMetadata meta = MacIconCatalog.All[i];
            iconStrip.AddChild(new MacIconButton(
                icon: meta.Glyph,
                isCircular: false,
                showBackground: true,
                tooltipText: meta.Name));
        }

        // Build an AOT-safe MacDataGrid using explicit ValueSelector delegates (zero reflection).
        var grid = new MacDataGrid
        {
            Height = 180f,
            ShowSummaryRow = true
        };
        grid.AddColumn(new MacDataGridColumn("Component", "Component", 200f)
        {
            ValueSelector = static item => ((FreezeComponentRow)item).Component,
            SummarySelector = static items => string.Format(CultureInfo.InvariantCulture, "{0} modules", items.Count)
        });
        grid.AddColumn(new MacDataGridColumn("Platform", "Platform", 180f)
        {
            ValueSelector = static item => ((FreezeComponentRow)item).Platform
        });
        grid.AddColumn(new MacDataGridColumn("Status", "Status", 120f, MacTextAlignment.End)
        {
            ValueSelector = static item => ((FreezeComponentRow)item).Status
        });
        grid.SetItems(new object[]
        {
            new FreezeComponentRow("MacUI.Sharp", "net48 / net8-11", "Frozen"),
            new FreezeComponentRow("MacUI.Sharp.Skia", "Skia 渲染API", "Verified"),
            new FreezeComponentRow("MacUI.Sharp.Win32", "Windows Win32", "AOT Ready"),
            new FreezeComponentRow("MacUI.Sharp.Linux", "X11 + Wayland", "AOT Ready")
        });
        Assert.Equal(4, grid.ViewItems.Count);

        var bodyStack = new MacStackPanel(MacOrientation.Vertical, 14f)
        {
            Padding = new MacThickness(20f)
        };
        bodyStack.AddChild(new MacCard("V0.5-RC4 Release Readiness", "Unified MacDesktopApp Pipeline")
        {
            Content = form
        });
        bodyStack.AddChild(iconStrip);
        bodyStack.AddChild(grid);

        var scrollViewer = new MacScrollViewer
        {
            SmoothScrolling = false,
            Content = bodyStack
        };

        MacWindowRoot root = MacDesktopApp.Create()
            .UseTitle("MacUI.Sharp V0.5-RC4", "Series 0.5 Freeze")
            .UseSize(960, 640)
            .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseContent(scrollViewer)
            .BuildRoot(out IDisposable binding);

        using (binding)
        {
            Assert.Same(scrollViewer, root.Content);
            Assert.IsType<MacFeedbackHost>(root.FeedbackOverlay);

            var logicalSize = new MacSize(800f, 520f);
            byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
                logicalSize,
                dpiScale: 2f,
                (canvas, size) => root.RenderToCanvas(canvas, size));

            Assert.NotNull(pngBytes);
            Assert.True(
                pngBytes.Length > 4096,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Expected Retina PNG snapshot > 4096 bytes, got {0} bytes.",
                    pngBytes.Length));

            // Standard 8-byte PNG signature (89 50 4E 47 0D 0A 1A 0A).
            Assert.Equal((byte)0x89, pngBytes[0]);
            Assert.Equal((byte)0x50, pngBytes[1]);
            Assert.Equal((byte)0x4E, pngBytes[2]);
            Assert.Equal((byte)0x47, pngBytes[3]);
            Assert.Equal((byte)0x0D, pngBytes[4]);
            Assert.Equal((byte)0x0A, pngBytes[5]);
            Assert.Equal((byte)0x1A, pngBytes[6]);
            Assert.Equal((byte)0x0A, pngBytes[7]);

            // Verify IHDR chunk reports exact 2x Retina dimensions (1600 x 1040).
            int pngWidth = (pngBytes[16] << 24) | (pngBytes[17] << 16) | (pngBytes[18] << 8) | pngBytes[19];
            int pngHeight = (pngBytes[20] << 24) | (pngBytes[21] << 16) | (pngBytes[22] << 8) | pngBytes[23];
            Assert.Equal(1600, pngWidth);
            Assert.Equal(1040, pngHeight);
        }
    }

    // -------------------------------------------------------------------------
    // 2. Nested Transforms: MacViewbox + MacScrollViewer + RenderTransform Inverse
    // -------------------------------------------------------------------------

    [Fact]
    public void NestedTransforms_ViewboxScrollViewerAndRenderTransform_PointToWindowAndPointFromWindowAreExactInverses()
    {
        var topSpacer = new MacBorder { Width = 280f, Height = 160f };
        var button = new MacPushButton("Nested Target")
        {
            Width = 120f,
            Height = 36f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top,
            Margin = new MacThickness(30f, 12f, 0f, 0f),
            RenderTransformOrigin = new MacPoint(0.5f, 0.5f),
            RenderTransform = new MacTransform2D(
                translateX: 18f,
                translateY: -9f,
                scaleX: 1.25f,
                scaleY: 0.85f,
                rotationDegrees: 22.5f)
        };
        var bottomSpacer = new MacBorder { Width = 280f, Height = 260f };

        var stack = new MacStackPanel(MacOrientation.Vertical, 0f)
        {
            Width = 360f
        };
        stack.AddChild(topSpacer);
        stack.AddChild(button);
        stack.AddChild(bottomSpacer);

        var scrollViewer = new MacScrollViewer
        {
            Width = 220f,
            Height = 180f,
            HorizontalScrollEnabled = true,
            VerticalScrollEnabled = true,
            SmoothScrolling = false,
            Content = stack
        };

        var viewbox = new MacViewbox(scrollViewer, MacImageStretch.Uniform)
        {
            Width = 440f,
            Height = 360f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top,
            Margin = new MacThickness(28f, 16f, 0f, 0f)
        };

        var root = new MacWindowRoot(MacTheme.Light()) { Content = viewbox };
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(720f, 540f));

        Assert.Equal(0, canvas.SaveDepth);
        Assert.InRange(Math.Abs(viewbox.ScaleX - 2f), 0f, 0.01f);
        Assert.InRange(Math.Abs(viewbox.ScaleY - 2f), 0f, 0.01f);

        scrollViewer.ScrollTo(45f, 110f);
        Assert.InRange(Math.Abs(scrollViewer.ScrollOffsetX - 45f), 0f, 0.05f);
        Assert.InRange(Math.Abs(scrollViewer.ScrollOffsetY - 110f), 0f, 0.05f);
        Assert.True(button.HasTransformInAncestorChain);

        MacPoint[] localSamples =
        {
            new(button.Bounds.Left, button.Bounds.Top),
            button.Bounds.Center,
            new(button.Bounds.Right, button.Bounds.Bottom),
            new(button.Bounds.Left + 15f, button.Bounds.Top + 10f),
            new(button.Bounds.Right - 18f, button.Bounds.Top + 26f)
        };

        for (int i = 0; i < localSamples.Length; i++)
        {
            MacPoint local = localSamples[i];
            MacPoint windowPoint = button.PointToWindow(local);

            // Confirm the composed Viewbox + ScrollViewer + RenderTransform actually moved the coordinate.
            Assert.True(
                Math.Abs(windowPoint.X - local.X) > 1f || Math.Abs(windowPoint.Y - local.Y) > 1f,
                "Expected nested Viewbox + ScrollViewer + RenderTransform to produce a non-identity window point.");

            MacPoint roundTripLocal = button.PointFromWindow(windowPoint);
            Assert.InRange(Math.Abs(roundTripLocal.X - local.X), 0f, 0.05f);
            Assert.InRange(Math.Abs(roundTripLocal.Y - local.Y), 0f, 0.05f);

            Assert.True(button.TryPointFromWindow(windowPoint, out MacPoint tryLocal));
            Assert.InRange(Math.Abs(tryLocal.X - local.X), 0f, 0.05f);
            Assert.InRange(Math.Abs(tryLocal.Y - local.Y), 0f, 0.05f);

            MacPoint roundTripWindow = button.PointToWindow(roundTripLocal);
            Assert.InRange(Math.Abs(roundTripWindow.X - windowPoint.X), 0f, 0.05f);
            Assert.InRange(Math.Abs(roundTripWindow.Y - windowPoint.Y), 0f, 0.05f);
        }

        // Hit-testing at the transformed center must resolve back to the exact nested button.
        MacPoint transformedCenter = button.PointToWindow(button.Bounds.Center);
        Assert.Same(button, root.HitTest(transformedCenter));
    }

    // -------------------------------------------------------------------------
    // 3. MacWindowRoot Partial Repaint Touching Top-Left Rounded Corner
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowRoot_PartialRepaintTouchingTopLeftRoundedCorner_MatchesFullRepaintPixels()
    {
        const int width = 480;
        const int height = 320;
        var viewport = new MacSize(width, height);
        MacTheme darkGlass = MacTheme.Dark(MacVisualStyle.LiquidGlass);

        var partialButton = new MacPushButton("Corner", MacButtonVariant.Secondary)
        {
            Width = 96f,
            Height = 28f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top,
            Margin = new MacThickness(4f, 4f, 0f, 0f)
        };
        var partialRoot = new MacWindowRoot(darkGlass)
        {
            EnablePartialRepaint = true,
            Content = partialButton
        };
        partialRoot.TitleBar.IsVisible = false;

        var fullButton = new MacPushButton("Corner", MacButtonVariant.Secondary)
        {
            Width = 96f,
            Height = 28f,
            HorizontalAlignment = MacLayoutHorizontalAlignment.Left,
            VerticalAlignment = MacLayoutVerticalAlignment.Top,
            Margin = new MacThickness(4f, 4f, 0f, 0f)
        };
        var fullRoot = new MacWindowRoot(darkGlass)
        {
            EnablePartialRepaint = false,
            Content = fullButton
        };
        fullRoot.TitleBar.IsVisible = false;

        using SkiaSurfaceHost partialHost = SkiaSurfaceHost.CreateSoftware(width, height);
        using SkiaSurfaceHost fullHost = SkiaSurfaceHost.CreateSoftware(width, height);

        // Baseline full frame on both software surfaces.
        partialRoot.RenderToCanvas(partialHost.BorrowCanvas(), viewport);
        fullRoot.RenderToCanvas(fullHost.BorrowCanvas(), viewport);
        partialHost.Flush();
        fullHost.Flush();

        Assert.Equal(new MacRect(4f, 4f, 96f, 28f), partialButton.Bounds);
        Assert.Equal(new MacRect(4f, 4f, 96f, 28f), fullButton.Bounds);
        Assert.Equal(fullHost.CopyPixelsBgra(), partialHost.CopyPixelsBgra());

        // Trigger visual-only updates touching the top-left rounded squircle corner across 5 partial frames.
        partialButton.Variant = MacButtonVariant.Primary;
        fullButton.Variant = MacButtonVariant.Primary;

        for (int i = 0; i < 5; i++)
        {
            partialButton.InvalidateVisual();
            partialRoot.RenderToCanvas(partialHost.BorrowCanvas(), viewport);
            Assert.True(partialRoot.LastFrameWasPartialRepaint);
            Assert.True(partialRoot.LastFrameDirtyRect.HasValue);
            MacRect dirtyRect = partialRoot.LastFrameDirtyRect.GetValueOrDefault();
            Assert.True(dirtyRect.Left < 1f);
            Assert.True(dirtyRect.Top < 1f);
        }

        fullButton.InvalidateVisual();
        fullRoot.RenderToCanvas(fullHost.BorrowCanvas(), viewport);
        Assert.False(fullRoot.LastFrameWasPartialRepaint);

        partialHost.Flush();
        fullHost.Flush();

        byte[] partialPixels = partialHost.CopyPixelsBgra();
        byte[] fullPixels = fullHost.CopyPixelsBgra();

        Assert.Equal(fullPixels.Length, partialPixels.Length);

        int maxChannelDiff = 0;
        for (int i = 0; i < fullPixels.Length; i++)
        {
            int diff = Math.Abs(partialPixels[i] - fullPixels[i]);
            if (diff > maxChannelDiff)
                maxChannelDiff = diff;
        }

        Assert.True(
            maxChannelDiff <= 2,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected partial repaint touching top-left rounded corner to match full repaint (maxChannelDiff <= 2), got {0}.",
                maxChannelDiff));

        // Top-left pixel (0, 0) outside the rounded squircle mask must remain fully transparent.
        Assert.Equal((byte)0, partialPixels[3]);
        Assert.Equal((byte)0, fullPixels[3]);
    }

    // -------------------------------------------------------------------------
    // 4. MacVirtualListView Throwing CustomItemRenderer Preserves SaveDepth
    // -------------------------------------------------------------------------

    [Fact]
    public void MacVirtualListView_ThrowingCustomRenderer_DoesNotCorruptCanvasSaveDepth()
    {
        var listView = new MacVirtualListView
        {
            Width = 320f,
            Height = 200f,
            ItemCount = 24,
            ItemHeight = 32f,
            CustomItemRenderer = (c, rowRect, index, _, _, theme) =>
            {
                if (index == 2)
                    throw new InvalidOperationException("Simulated custom item renderer failure.");

                c.DrawRect(rowRect, new MacSolidBrush(theme.CardBackground));
            }
        };

        listView.Measure(new MacSize(320f, 200f));
        listView.Arrange(new MacRect(0f, 0f, 320f, 200f));

        // Direct render: exception propagates cleanly and SaveDepth returns to 0 via finally.
        var directCanvas = new RecordingCanvas();
        InvalidOperationException directEx = Assert.Throws<InvalidOperationException>(() => listView.Render(directCanvas));
        Assert.Contains("Simulated custom item renderer failure", directEx.Message, StringComparison.Ordinal);
        Assert.Equal(0, directCanvas.SaveDepth);

        // Hosted inside MacWindowRoot: outer window chrome save/restore also stays balanced at 0.
        var root = new MacWindowRoot(MacTheme.Light()) { Content = listView };
        var rootCanvas = new RecordingCanvas();
        Assert.Throws<InvalidOperationException>(() => root.RenderToCanvas(rootCanvas, new MacSize(420f, 280f)));
        Assert.Equal(0, rootCanvas.SaveDepth);

        // After removing the faulty renderer, subsequent rendering succeeds cleanly with SaveDepth == 0.
        listView.CustomItemRenderer = null;
        rootCanvas.Reset();
        root.RenderToCanvas(rootCanvas, new MacSize(420f, 280f));
        Assert.Equal(0, rootCanvas.SaveDepth);
        Assert.True(listView.LastRenderedRowCount > 0);
    }

    // -------------------------------------------------------------------------
    // 5. MacDataGrid Classic Theme Header Never Invokes BackdropBlur
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_ClassicThemeHeader_DoesNotInvokeBackdropBlur()
    {
        var grid = new MacDataGrid
        {
            Width = 480f,
            Height = 240f,
            ShowSummaryRow = true,
            LocalTheme = MacTheme.Light(MacVisualStyle.Classic)
        };
        grid.AddColumn(new MacDataGridColumn("Component", "Component", 180f)
        {
            ValueSelector = static item => ((FreezeComponentRow)item).Component,
            SummarySelector = static rows => string.Format(CultureInfo.InvariantCulture, "Total: {0}", rows.Count)
        });
        grid.AddColumn(new MacDataGridColumn("Platform", "Platform", 160f)
        {
            ValueSelector = static item => ((FreezeComponentRow)item).Platform
        });
        grid.AddColumn(new MacDataGridColumn("Status", "Status", 120f)
        {
            ValueSelector = static item => ((FreezeComponentRow)item).Status
        });
        grid.SetItems(new object[]
        {
            new FreezeComponentRow("Core", "Windows / Linux", "Pass"),
            new FreezeComponentRow("Skia", "Hardware / Software", "Pass"),
            new FreezeComponentRow("Desktop", "Metapackage", "Pass")
        });

        grid.Measure(new MacSize(480f, 240f));
        grid.Arrange(new MacRect(0f, 0f, 480f, 240f));

        // Light Classic theme: zero DrawBackdropBlur calls.
        var lightClassicCanvas = new RecordingCanvas();
        grid.Render(lightClassicCanvas);
        Assert.True(lightClassicCanvas.Records.Count > 0);
        Assert.Equal(0, lightClassicCanvas.SaveDepth);
        Assert.Equal(0, lightClassicCanvas.CountCommands(nameof(IMacCanvas.DrawBackdropBlur)));
        Assert.False(lightClassicCanvas.HasCommand(nameof(IMacCanvas.DrawBackdropBlur)));

        // Dark Classic theme: also zero DrawBackdropBlur calls.
        grid.LocalTheme = MacTheme.Dark(MacVisualStyle.Classic);
        var darkClassicCanvas = new RecordingCanvas();
        grid.Render(darkClassicCanvas);
        Assert.Equal(0, darkClassicCanvas.SaveDepth);
        Assert.Equal(0, darkClassicCanvas.CountCommands(nameof(IMacCanvas.DrawBackdropBlur)));

        // Positive control: LiquidGlass theme invokes DrawBackdropBlur for the sticky frosted header.
        grid.LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass);
        var glassCanvas = new RecordingCanvas();
        grid.Render(glassCanvas);
        Assert.Equal(0, glassCanvas.SaveDepth);
        Assert.True(glassCanvas.CountCommands(nameof(IMacCanvas.DrawBackdropBlur)) >= 1);
    }

    // -------------------------------------------------------------------------
    // 6. PlatformInfo Runtime OS Consistency Across All 5 TFMs
    // -------------------------------------------------------------------------

    [Fact]
    public void PlatformInfo_MatchesRuntimeOs_AndIsConsistent()
    {
        bool runtimeWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        bool runtimeLinux = RuntimeInformation.IsOSPlatform(OSPlatform.Linux);

        Assert.Equal(runtimeWindows, PlatformInfo.IsWindows);
        Assert.Equal(runtimeLinux, PlatformInfo.IsLinux);
        Assert.False(PlatformInfo.IsWindows && PlatformInfo.IsLinux);

#if NET8_0_OR_GREATER
        Assert.Equal(OperatingSystem.IsWindows(), PlatformInfo.IsWindows);
        Assert.Equal(OperatingSystem.IsLinux(), PlatformInfo.IsLinux);
#endif

        if (PlatformInfo.IsWindows)
        {
            Assert.Equal(DesktopPlatform.Windows, PlatformInfo.Current);
            Assert.Equal(PlatformID.Win32NT, Environment.OSVersion.Platform);
        }
        else if (PlatformInfo.IsLinux)
        {
            Assert.Equal(DesktopPlatform.Linux, PlatformInfo.Current);
            Assert.Equal(PlatformID.Unix, Environment.OSVersion.Platform);
        }
        else
        {
            Assert.Equal(DesktopPlatform.Unknown, PlatformInfo.Current);
        }

        // Repeated queries remain deterministic and consistent.
        bool firstWindows = PlatformInfo.IsWindows;
        bool firstLinux = PlatformInfo.IsLinux;
        DesktopPlatform firstCurrent = PlatformInfo.Current;
        Assert.Equal(firstWindows, PlatformInfo.IsWindows);
        Assert.Equal(firstLinux, PlatformInfo.IsLinux);
        Assert.Equal(firstCurrent, PlatformInfo.Current);
    }

    // -------------------------------------------------------------------------
    // 7. MacAppBuilder Actionable NativeAOT Guidance & MacPlatformRegistry Isolation
    // -------------------------------------------------------------------------

    [Fact]
    public void MacAppBuilder_ActionableAotGuidance_WhenNoHostRegistered()
    {
        MacDesktopApp.EnsurePlatformRegistered();

        // Null-argument guards protect global platform registries against corruption.
        Assert.Throws<ArgumentNullException>(() => MacPlatformRegistry.RegisterWin32HostFactory(null!));
        Assert.Throws<ArgumentNullException>(() => MacPlatformRegistry.RegisterLinuxHostFactory(null!));
        Assert.Throws<ArgumentNullException>(() => MacApp.RegisterWindowsHostFactory(null!));
        Assert.Throws<ArgumentNullException>(() => MacApp.RegisterLinuxHostFactory(null!));

        // Verify the actionable NativeAOT/trimmed guidance message emitted when no host is registered.
        FieldInfo? guidanceFieldOrNull = typeof(MacApp).GetField(
            "MissingPlatformHostMessage",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(guidanceFieldOrNull);
        FieldInfo guidanceField = guidanceFieldOrNull!;
        string? guidanceOrNull = guidanceField.GetRawConstantValue() as string;
        Assert.False(string.IsNullOrWhiteSpace(guidanceOrNull));
        string guidance = guidanceOrNull!;
        Assert.Contains("NativeAOT", guidance, StringComparison.Ordinal);
        Assert.Contains("MacUI.Sharp.Desktop", guidance, StringComparison.Ordinal);
        Assert.Contains("MacDesktopApp.Create()", guidance, StringComparison.Ordinal);
        Assert.Contains("UseDesktopPlatform()", guidance, StringComparison.Ordinal);
        Assert.Contains("UseWin32()", guidance, StringComparison.Ordinal);
        Assert.Contains("UseLinux()", guidance, StringComparison.Ordinal);

        // Verify missing-assembly reflection fallback fails gracefully and captures loadFailure.
        MethodInfo? tryReflectMethodOrNull = typeof(MacApp).GetMethod(
            "TryCreateHostByReflection",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(tryReflectMethodOrNull);
        MethodInfo tryReflectMethod = tryReflectMethodOrNull!;
        object?[] reflectArgs =
        {
            "MacUI.Sharp.NonExistent.MissingPlatformHost",
            "MacUI.Sharp.NonExistent.Assembly",
            null
        };
        object? missingHost = tryReflectMethod.Invoke(null, reflectArgs);
        Assert.Null(missingHost);
        Assert.IsAssignableFrom<Exception>(reflectArgs[2]);

        // Snapshot global static factories so finally guarantees bit-for-bit restoration.
        FieldInfo? registryWin32FieldOrNull = typeof(MacPlatformRegistry).GetField(
            "_win32Factory",
            BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo? registryLinuxFieldOrNull = typeof(MacPlatformRegistry).GetField(
            "_linuxFactory",
            BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo? appWin32FieldOrNull = typeof(MacApp).GetField(
            "_windowsHostFactory",
            BindingFlags.NonPublic | BindingFlags.Static);
        FieldInfo? appLinuxFieldOrNull = typeof(MacApp).GetField(
            "_linuxHostFactory",
            BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo? createDefaultHostMethodOrNull = typeof(MacApp).GetMethod(
            "CreateDefaultPlatformHost",
            BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(registryWin32FieldOrNull);
        Assert.NotNull(registryLinuxFieldOrNull);
        Assert.NotNull(appWin32FieldOrNull);
        Assert.NotNull(appLinuxFieldOrNull);
        Assert.NotNull(createDefaultHostMethodOrNull);

        FieldInfo registryWin32Field = registryWin32FieldOrNull!;
        FieldInfo registryLinuxField = registryLinuxFieldOrNull!;
        FieldInfo appWin32Field = appWin32FieldOrNull!;
        FieldInfo appLinuxField = appLinuxFieldOrNull!;
        MethodInfo createDefaultHostMethod = createDefaultHostMethodOrNull!;

        object? savedRegistryWin32 = registryWin32Field.GetValue(null);
        object? savedRegistryLinux = registryLinuxField.GetValue(null);
        object? savedAppWin32 = appWin32Field.GetValue(null);
        object? savedAppLinux = appLinuxField.GetValue(null);

        try
        {
            // When cleared, MacPlatformRegistry returns null safely rather than throwing.
            registryWin32Field.SetValue(null, null);
            registryLinuxField.SetValue(null, null);
            Assert.Null(MacPlatformRegistry.TryCreateWin32Host());
            Assert.Null(MacPlatformRegistry.TryCreateLinuxHost());

            // Registering a reflection-free factory in MacPlatformRegistry takes precedence in
            // MacApp.CreateDefaultPlatformHost() and powers MacApp.Create().Run() without UseHost(...).
            if (PlatformInfo.IsWindows || PlatformInfo.IsLinux)
            {
                var probeHost = new HeadlessTestPlatformHost();
                if (PlatformInfo.IsWindows)
                    MacPlatformRegistry.RegisterWin32HostFactory(() => probeHost);
                else
                    MacPlatformRegistry.RegisterLinuxHostFactory(() => probeHost);

                object? created = createDefaultHostMethod.Invoke(null, null);
                Assert.Same(probeHost, created);

                var runHost = new HeadlessTestPlatformHost();
                if (PlatformInfo.IsWindows)
                    MacPlatformRegistry.RegisterWin32HostFactory(() => runHost);
                else
                    MacPlatformRegistry.RegisterLinuxHostFactory(() => runHost);

                MacApp.Create()
                    .UseTitle("Registry Dispatch Verification")
                    .UseContent(new MacLabel("Resolved via MacPlatformRegistry"))
                    .Run();

                Assert.Equal(1, runHost.RunCount);
                Assert.True(runHost.IsDisposed);
            }
        }
        finally
        {
            registryWin32Field.SetValue(null, savedRegistryWin32);
            registryLinuxField.SetValue(null, savedRegistryLinux);
            appWin32Field.SetValue(null, savedAppWin32);
            appLinuxField.SetValue(null, savedAppLinux);

            // Guarantee the active OS factory remains healthy even if the snapshot was null prior to init.
            if (PlatformInfo.IsWindows && registryWin32Field.GetValue(null) == null)
                MacPlatformRegistry.RegisterWin32HostFactory(static () => new Win32PlatformHost());
            else if (PlatformInfo.IsLinux && registryLinuxField.GetValue(null) == null)
                MacPlatformRegistry.RegisterLinuxHostFactory(static () => new LinuxPlatformHost());
        }

        // Verify global platform registration is completely intact after restoration.
        if (PlatformInfo.IsWindows)
        {
            using IPlatformHost? restored = MacPlatformRegistry.TryCreateWin32Host();
            Assert.IsType<Win32PlatformHost>(restored);
        }
        else if (PlatformInfo.IsLinux)
        {
            using IPlatformHost? restored = MacPlatformRegistry.TryCreateLinuxHost();
            Assert.IsType<LinuxPlatformHost>(restored);
        }
    }

    // -------------------------------------------------------------------------
    // Minimal Deterministic Test Models & Doubles
    // -------------------------------------------------------------------------

    private sealed class FreezeComponentRow
    {
        public FreezeComponentRow(string component, string platform, string status)
        {
            Component = component;
            Platform = platform;
            Status = status;
        }

        public string Component { get; }
        public string Platform { get; }
        public string Status { get; }
    }

    private sealed class HeadlessTestPlatformHost : IPlatformHost
    {
        public string PlatformName => "HeadlessFreezeTestHost";
        public int RunCount { get; private set; }
        public bool IsDisposed { get; private set; }

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        {
            return new HeadlessTestPlatformWindow
            {
                Title = windowOptions.Title,
                ClientSize = new MacSize(windowOptions.Width, windowOptions.Height)
            };
        }

        public void Run(IPlatformWindow mainWindow)
        {
            RunCount++;
        }

        public void RequestExit()
        {
        }

        public void PostToUiThread(Action action)
        {
            action?.Invoke();
        }

        public void Dispose()
        {
            IsDisposed = true;
        }
    }

    private sealed class HeadlessTestPlatformWindow : IPlatformWindow
    {
        public IntPtr NativeHandle => IntPtr.Zero;
        public MacSize ClientSize { get; set; } = new(640f, 400f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "HeadlessFreezeTestSoftware";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "HeadlessFreezeTestSoftware", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; } = MacWindowMinimizeEffect.None;
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost => null;
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public void Show() { }
        public void Close() { }
        public void Minimize() { }
        public void ToggleMaximize() { }
        public void BeginWindowDrag() { }
        public void SetCursor(MacCursorType cursor) { }
        public void Invalidate() { }
        public void PlayMinimizeEffectPreview() { }
        public void PlayMaximizeEffectPreview() { }
        public void SetImeCaretRect(MacRect dipRect) { }
        public void SetWindowIcon(MacImageSource? icon) { }
        public void SetBackdrop(MacWindowBackdropType backdrop) { }
        public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0) { }
        public void Dispose() { }

        public event Action<IMacCanvas, MacSize, float>? RenderFrame { add { } remove { } }
        public event Action<MacSize>? Resized { add { } remove { } }
        public event Action<float>? DpiChanged { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerReleased { add { } remove { } }
        public event Action? PointerExited { add { } remove { } }
        public event Action<MacScrollEventArgs>? ScrollWheel { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyDown { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyUp { add { } remove { } }
        public event Action<MacTextInputEventArgs>? TextInput { add { } remove { } }
        public event Action<MacImeCompositionEventArgs>? ImeComposition { add { } remove { } }
        public event Action<bool>? ActivationChanged { add { } remove { } }
        public event Action<MacWindowClosingEventArgs>? Closing { add { } remove { } }
        public event Action<MacFileDropEventArgs>? FilesDropped { add { } remove { } }
        public event Action<MacThemeMode>? SystemThemeChanged { add { } remove { } }
        public event Action? Closed { add { } remove { } }
    }
}
