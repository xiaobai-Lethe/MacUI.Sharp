using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V07;

/// <summary>
/// Series 0.7 Freeze (<c>V0.7-RC4</c>) cross-platform capability symmetry, unified facade,
/// self-healing graphics fallback, multi-monitor, theme, tray, and file-dialog parity regression suite.
/// Runs deterministically across all 5 target frameworks (<c>net48</c> and <c>net8.0</c>–<c>net11.0</c>)
/// on both Windows and headless Linux CI runners without opening live native OS windows or dialogs.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V07RC4Series07FreezeAndPlatformParityTests : IDisposable
{
    public V07RC4Series07FreezeAndPlatformParityTests()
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
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        MacScreen.RegisterProvider(null);
    }

    // -------------------------------------------------------------------------
    // 1. Windows <-> Linux Window & Platform Capability Symmetry Matrix
    // -------------------------------------------------------------------------

    [Fact]
    public void WindowCapabilitySymmetryMatrix_Win32X11AndWayland_ImplementExpectedSharedAndPlatformContracts()
    {
        Type[] allNativeWindowTypes =
        {
            typeof(Win32Window),
            typeof(X11Window),
            typeof(WaylandWindow)
        };

        // Shared core window capabilities required across Windows (Win32), Linux X11, and Linux Native Wayland.
        Type[] universalWindowCapabilities =
        {
            typeof(IPlatformWindow),
            typeof(IPerformanceWindowCapability),
            typeof(IAdvancedWindowCapability),
            typeof(IWindowTitleBarThemeCapability),
            typeof(IPointerCaptureLossCapability),
            typeof(IOsPopupHostCapability)
        };

        for (int w = 0; w < allNativeWindowTypes.Length; w++)
        {
            Type windowType = allNativeWindowTypes[w];
            for (int c = 0; c < universalWindowCapabilities.Length; c++)
            {
                Type capabilityType = universalWindowCapabilities[c];
                Assert.True(
                    capabilityType.IsAssignableFrom(windowType),
                    $"Expected {windowType.Name} to implement {capabilityType.Name}.");
            }
        }

        // Win32 & X11 Series 0.7 desktop capability parity (attention, max-size constraints, dirty-rect, OS DnD).
        Type[] win32AndX11WindowTypes =
        {
            typeof(Win32Window),
            typeof(X11Window)
        };

        Type[] win32AndX11Capabilities =
        {
            typeof(IWindowAttentionCapability),
            typeof(IWindowSizeConstraintsCapability),
            typeof(IDirtyRectPresentCapability),
            typeof(IOsDragDropCapability)
        };

        for (int w = 0; w < win32AndX11WindowTypes.Length; w++)
        {
            Type windowType = win32AndX11WindowTypes[w];
            for (int c = 0; c < win32AndX11Capabilities.Length; c++)
            {
                Type capabilityType = win32AndX11Capabilities[c];
                Assert.True(
                    capabilityType.IsAssignableFrom(windowType),
                    $"Expected {windowType.Name} to implement {capabilityType.Name}.");
            }
        }

        // Inline IME composition mode negotiation parity on Win32 Imm32 and Wayland zwp_text_input_v3
        // (X11 uses XIM spot-location positioning via IPlatformWindow.SetImeCaretRect).
        Type[] inlineImeWindowTypes =
        {
            typeof(Win32Window),
            typeof(WaylandWindow)
        };

        Type[] inlineImeCapabilities =
        {
            typeof(IImeCompositionCapability),
            typeof(IImeCompositionRefreshCapability)
        };

        for (int w = 0; w < inlineImeWindowTypes.Length; w++)
        {
            Type windowType = inlineImeWindowTypes[w];
            for (int c = 0; c < inlineImeCapabilities.Length; c++)
            {
                Type capabilityType = inlineImeCapabilities[c];
                Assert.True(
                    capabilityType.IsAssignableFrom(windowType),
                    $"Expected {windowType.Name} to implement {capabilityType.Name}.");
            }
        }
    }

    [Fact]
    public void PlatformServiceSymmetryMatrix_HostsClipboardsPopupsChildHostsAndPresenters_ExposeUnifiedContracts()
    {
        // Platform hosts
        Assert.True(typeof(IPlatformHost).IsAssignableFrom(typeof(Win32PlatformHost)));
        Assert.True(typeof(IPlatformHost).IsAssignableFrom(typeof(LinuxPlatformHost)));

        // OS-level borderless floating popups across Win32, X11, and Wayland
        Assert.True(typeof(IOsPopupWindow).IsAssignableFrom(typeof(Win32OsPopupWindow)));
        Assert.True(typeof(IOsPopupWindow).IsAssignableFrom(typeof(X11OsPopupWindow)));
        Assert.True(typeof(IOsPopupWindow).IsAssignableFrom(typeof(WaylandOsPopupWindow)));

        // Clipboard implementations across Win32, X11, and Wayland
        Assert.True(typeof(IMacClipboard).IsAssignableFrom(typeof(Win32Clipboard)));
        Assert.True(typeof(IRichClipboard).IsAssignableFrom(typeof(Win32Clipboard)));
        Assert.True(typeof(IMacClipboard).IsAssignableFrom(typeof(X11Clipboard)));
        Assert.True(typeof(IRichClipboard).IsAssignableFrom(typeof(X11Clipboard)));
        Assert.True(typeof(IMacClipboard).IsAssignableFrom(typeof(WaylandClipboardAndDnd)));

        // Native child handle hosts
        Assert.True(typeof(IMacNativeChildHost).IsAssignableFrom(typeof(Win32NativeChildHost)));
        Assert.True(typeof(IMacNativeChildHost).IsAssignableFrom(typeof(X11NativeChildHost)));

        // Retained software & GPU surface presenters
        Type[] softwarePresenters =
        {
            typeof(Win32SoftwarePresenter),
            typeof(X11SoftwarePresenter)
        };
        for (int i = 0; i < softwarePresenters.Length; i++)
        {
            Assert.True(typeof(ISurfacePresenter).IsAssignableFrom(softwarePresenters[i]));
            Assert.True(typeof(IRetainedSurfaceCapability).IsAssignableFrom(softwarePresenters[i]));
            Assert.True(typeof(IDirtyRectPresentCapability).IsAssignableFrom(softwarePresenters[i]));
        }

        Type[] gpuPresenters =
        {
            typeof(Win32AngleEglPresenter),
            typeof(Win32WglPresenter),
            typeof(Win32VulkanPresenter),
            typeof(X11GlxEglPresenter)
        };
        for (int i = 0; i < gpuPresenters.Length; i++)
        {
            Assert.True(typeof(ISurfacePresenter).IsAssignableFrom(gpuPresenters[i]));
            Assert.True(typeof(IRetainedSurfaceCapability).IsAssignableFrom(gpuPresenters[i]));
        }

        // Multi-monitor, system theme, system tray, and file dialog providers
        Assert.True(typeof(IMacScreenProvider).IsAssignableFrom(typeof(Win32ScreenProvider)));
        Assert.True(typeof(IMacScreenProvider).IsAssignableFrom(typeof(X11ScreenProvider)));
        Assert.True(typeof(IMacScreenProvider).IsAssignableFrom(typeof(WaylandScreenProvider)));
        Assert.True(typeof(IMacSystemThemeProvider).IsAssignableFrom(typeof(Win32SystemThemeProvider)));
        Assert.True(typeof(IMacSystemThemeProvider).IsAssignableFrom(typeof(LinuxSystemThemeProvider)));
        Assert.True(typeof(IMacTrayIconBackend).IsAssignableFrom(typeof(Win32TrayIcon)));
        Assert.True(typeof(IMacTrayIconBackend).IsAssignableFrom(typeof(LinuxTrayIcon)));
        Assert.True(typeof(IMacFileDialogProvider).IsAssignableFrom(typeof(Win32FileDialogProvider)));
        Assert.True(typeof(IMacFileDialogProvider).IsAssignableFrom(typeof(LinuxFileDialogProvider)));
    }

    // -------------------------------------------------------------------------
    // 2. MacWindowManager Unified Series 0.7 Facade Tests
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowManager_AttentionAndSizeConstraints_DispatchToCapableWindowAndClampNegativeValues()
    {
        var window = new CapableMockWindow();
        MacImageSource badge = CreateTestBadge("v07-badge");

        // FlashWindow with default parameters
        Assert.True(MacWindowManager.FlashWindow(window));
        Assert.Equal(1, window.FlashCallCount);
        Assert.Equal(MacWindowFlashMode.UntilForeground, window.LastFlashMode);
        Assert.Equal(3, window.LastFlashCount);

        // FlashWindow clamps negative flash count to 0
        Assert.True(MacWindowManager.FlashWindow(window, MacWindowFlashMode.All, -7));
        Assert.Equal(2, window.FlashCallCount);
        Assert.Equal(MacWindowFlashMode.All, window.LastFlashMode);
        Assert.Equal(0, window.LastFlashCount);

        // FlashWindow stop clears flashing cleanly
        Assert.True(MacWindowManager.FlashWindow(window, MacWindowFlashMode.Stop, 0));
        Assert.Equal(3, window.FlashCallCount);
        Assert.Equal(MacWindowFlashMode.Stop, window.LastFlashMode);
        Assert.Equal(0, window.LastFlashCount);

        // SetTaskbarOverlayIcon sets and clears badge icon + accessibility description
        Assert.True(MacWindowManager.SetTaskbarOverlayIcon(window, badge, "Background sync active"));
        Assert.Equal(1, window.OverlayCallCount);
        Assert.Same(badge, window.LastOverlayIcon);
        Assert.Equal("Background sync active", window.LastOverlayDescription);

        Assert.True(MacWindowManager.SetTaskbarOverlayIcon(window, null, null));
        Assert.Equal(2, window.OverlayCallCount);
        Assert.Null(window.LastOverlayIcon);
        Assert.Null(window.LastOverlayDescription);

        // SetMaxWindowSize & GetMaxWindowSize round-trip exact positive values
        Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize(window));
        Assert.True(MacWindowManager.SetMaxWindowSize(window, 1600, 960));
        Assert.Equal(1600, window.MaxWidth);
        Assert.Equal(960, window.MaxHeight);
        Assert.Equal((1600, 960), MacWindowManager.GetMaxWindowSize(window));

        // Negative max dimensions clamp cleanly to 0 (unconstrained)
        Assert.True(MacWindowManager.SetMaxWindowSize(window, -250, -120));
        Assert.Equal(0, window.MaxWidth);
        Assert.Equal(0, window.MaxHeight);
        Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize(window));

        // GetMaxWindowSize defensively clamps negative values returned by an underlying implementation
        window.ForceRawMaxSize(-42, 720);
        Assert.Equal((0, 720), MacWindowManager.GetMaxWindowSize(window));
    }

    [Fact]
    public void MacWindowManager_UnsupportedWindowAndNullGuards_ReturnFalseAndZeroTupleSafely()
    {
        MacImageSource badge = CreateTestBadge("v07-null-guard");

        // Null IPlatformWindow and null MacWindowRoot guards
        Assert.False(MacWindowManager.FlashWindow((IPlatformWindow?)null));
        Assert.False(MacWindowManager.FlashWindow((MacWindowRoot?)null));
        Assert.False(MacWindowManager.SetTaskbarOverlayIcon((IPlatformWindow?)null, badge, "Alert"));
        Assert.False(MacWindowManager.SetTaskbarOverlayIcon((MacWindowRoot?)null, badge, "Alert"));
        Assert.False(MacWindowManager.SetMaxWindowSize((IPlatformWindow?)null, 1280, 720));
        Assert.False(MacWindowManager.SetMaxWindowSize((MacWindowRoot?)null, 1280, 720));
        Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize((IPlatformWindow?)null));
        Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize((MacWindowRoot?)null));

        // Unattached MacWindowRoot returns false / (0, 0)
        var unattachedRoot = new MacWindowRoot(MacTheme.Light());
        Assert.False(MacWindowManager.FlashWindow(unattachedRoot, MacWindowFlashMode.Caption, 2));
        Assert.False(MacWindowManager.SetTaskbarOverlayIcon(unattachedRoot, badge, "Unattached"));
        Assert.False(MacWindowManager.SetMaxWindowSize(unattachedRoot, 1440, 900));
        Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize(unattachedRoot));

        // Window implementing only IPlatformWindow (no Series 0.7 optional capabilities) falls back safely
        var unsupportedWindow = new BasicUnsupportedMockWindow();
        Assert.False(MacWindowManager.FlashWindow(unsupportedWindow, MacWindowFlashMode.Tray, 2));
        Assert.False(MacWindowManager.SetTaskbarOverlayIcon(unsupportedWindow, badge, "Unsupported"));
        Assert.False(MacWindowManager.SetMaxWindowSize(unsupportedWindow, 1440, 900));
        Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize(unsupportedWindow));

        // Attached to MacWindowRoot also falls back safely without throwing
        var attachedRoot = new MacWindowRoot(MacTheme.Light());
        attachedRoot.AttachPlatformWindow(unsupportedWindow);
        try
        {
            Assert.False(MacWindowManager.FlashWindow(attachedRoot));
            Assert.False(MacWindowManager.SetTaskbarOverlayIcon(attachedRoot, badge, "Unsupported"));
            Assert.False(MacWindowManager.SetMaxWindowSize(attachedRoot, 1440, 900));
            Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize(attachedRoot));
        }
        finally
        {
            attachedRoot.DetachPlatformWindow();
        }
    }

    [Fact]
    public void MacWindowManager_MacWindowRootOverloadsAndOpenMaxSizePropagation_WorkEndToEnd()
    {
        var capableWindow = new CapableMockWindow();
        var root = new MacWindowRoot(MacTheme.Light());
        MacImageSource badge = CreateTestBadge("v07-root-badge");

        root.AttachPlatformWindow(capableWindow);
        try
        {
            Assert.True(MacWindowManager.FlashWindow(root, MacWindowFlashMode.Tray, 4));
            Assert.Equal(MacWindowFlashMode.Tray, capableWindow.LastFlashMode);
            Assert.Equal(4, capableWindow.LastFlashCount);

            Assert.True(MacWindowManager.SetTaskbarOverlayIcon(root, badge, "3 unread"));
            Assert.Same(badge, capableWindow.LastOverlayIcon);
            Assert.Equal("3 unread", capableWindow.LastOverlayDescription);

            Assert.True(MacWindowManager.SetMaxWindowSize(root, 1920, 1080));
            Assert.Equal((1920, 1080), MacWindowManager.GetMaxWindowSize(root));
            Assert.Equal((1920, 1080), MacWindowManager.GetMaxWindowSize(capableWindow));
        }
        finally
        {
            root.DetachPlatformWindow();
        }

        // Once detached, root overloads cleanly return false / (0, 0)
        Assert.False(MacWindowManager.FlashWindow(root));
        Assert.False(MacWindowManager.SetTaskbarOverlayIcon(root, null));
        Assert.False(MacWindowManager.SetMaxWindowSize(root, 800, 600));
        Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize(root));

        // Verify MacWindowManager.Open propagates and clamps MaxWidth / MaxHeight into IPlatformHost.CreateWindow
        var mockHost = new MockPlatformHost(createCapableWindow: true);
        MacWindowManager.BindHost(mockHost);
        try
        {
            var openOptions = new MacWindowOptions
            {
                Title = "Constrained Secondary",
                Width = 800,
                Height = 600,
                MaxWidth = 1440,
                MaxHeight = 900
            };

            using MacManagedWindow managed = MacWindowManager.Open(openOptions, _ => new MacBorder());
            Assert.NotNull(mockHost.LastWindowOptions);
            Assert.Equal(1440, mockHost.LastWindowOptions!.MaxWidth);
            Assert.Equal(900, mockHost.LastWindowOptions.MaxHeight);
            Assert.Equal((1440, 900), MacWindowManager.GetMaxWindowSize(managed.Root));

            var negativeOptions = new MacWindowOptions
            {
                Title = "Clamped Secondary",
                Width = 640,
                Height = 480,
                MaxWidth = -100,
                MaxHeight = 720
            };

            using MacManagedWindow clampedManaged = MacWindowManager.Open(negativeOptions, _ => new MacBorder());
            Assert.NotNull(mockHost.LastWindowOptions);
            Assert.Equal(0, mockHost.LastWindowOptions!.MaxWidth);
            Assert.Equal(720, mockHost.LastWindowOptions.MaxHeight);
            Assert.Equal((0, 720), MacWindowManager.GetMaxWindowSize(clampedManaged.Root));
        }
        finally
        {
            MacWindowManager.CloseAll();
            MacWindowManager.UnbindHost();
        }
    }

    // -------------------------------------------------------------------------
    // 3. MacDesktopApp Fluent Builder Tests (Series 0.7 Extensions)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDesktopApp_WithLiquidGlassRefractionAndPreferredSubpixelGeometry_UpdateAndRestoreMacConfig()
    {
        bool savedRefractionEnabled = MacConfig.LiquidGlassRefractionEnabled;
        float savedRefractionStrength = MacConfig.LiquidGlassRefractionStrength;
        MacSubpixelGeometry savedSubpixelGeometry = MacConfig.PreferredSubpixelGeometry;

        try
        {
            MacAppBuilder builder = MacDesktopApp.Create();
            Assert.NotNull(builder);

            // WithLiquidGlassRefraction returns same builder and synchronizes MacConfig
            MacAppBuilder chained1 = builder.WithLiquidGlassRefraction(enabled: false, strength: 0.72f);
            Assert.Same(builder, chained1);
            Assert.False(MacConfig.LiquidGlassRefractionEnabled);
            Assert.Equal(0.72f, MacConfig.LiquidGlassRefractionStrength);

            // Strength clamps cleanly into [0..1] and ignores NaN / Infinity
            builder.WithLiquidGlassRefraction(enabled: true, strength: 2.5f);
            Assert.True(MacConfig.LiquidGlassRefractionEnabled);
            Assert.Equal(1f, MacConfig.LiquidGlassRefractionStrength);

            builder.WithLiquidGlassRefraction(enabled: true, strength: -0.4f);
            Assert.Equal(0f, MacConfig.LiquidGlassRefractionStrength);

            builder.WithLiquidGlassRefraction(enabled: true, strength: 0.45f);
            builder.WithLiquidGlassRefraction(enabled: true, strength: float.NaN);
            Assert.Equal(0.45f, MacConfig.LiquidGlassRefractionStrength);

            builder.WithLiquidGlassRefraction(enabled: true, strength: float.PositiveInfinity);
            Assert.Equal(0.45f, MacConfig.LiquidGlassRefractionStrength);

            // WithPreferredSubpixelGeometry returns same builder and synchronizes MacConfig
            MacAppBuilder chained2 = builder.WithPreferredSubpixelGeometry(MacSubpixelGeometry.BgrHorizontal);
            Assert.Same(builder, chained2);
            Assert.Equal(MacSubpixelGeometry.BgrHorizontal, MacConfig.PreferredSubpixelGeometry);

            builder.WithPreferredSubpixelGeometry(MacSubpixelGeometry.RgbVertical);
            Assert.Equal(MacSubpixelGeometry.RgbVertical, MacConfig.PreferredSubpixelGeometry);

            // Null builder guards across all MacDesktopExtensions methods
            MacAppBuilder nullBuilder = null!;
            Assert.Throws<ArgumentNullException>(() => nullBuilder.UseDesktopPlatform());
            Assert.Throws<ArgumentNullException>(() => nullBuilder.WithMaxWindowSize(1200, 800));
            Assert.Throws<ArgumentNullException>(() => nullBuilder.WithSnapLayoutHitTest(true));
            Assert.Throws<ArgumentNullException>(() => nullBuilder.WithLiquidGlassRefraction(true, 0.35f));
            Assert.Throws<ArgumentNullException>(() => nullBuilder.WithPreferredSubpixelGeometry(MacSubpixelGeometry.Auto));
        }
        finally
        {
            MacConfig.LiquidGlassRefractionEnabled = savedRefractionEnabled;
            MacConfig.LiquidGlassRefractionStrength = savedRefractionStrength;
            MacConfig.PreferredSubpixelGeometry = savedSubpixelGeometry;
        }
    }

    [Fact]
    public void MacDesktopApp_WithMaxWindowSizeAndWithSnapLayoutHitTest_ConfigureWindowAndRootViaMockHost()
    {
        bool savedRefractionEnabled = MacConfig.LiquidGlassRefractionEnabled;
        float savedRefractionStrength = MacConfig.LiquidGlassRefractionStrength;
        MacSubpixelGeometry savedSubpixelGeometry = MacConfig.PreferredSubpixelGeometry;

        try
        {
            // 1. Capable window receives max-size constraints and root receives Snap Layout hit-test toggle
            var capableHost = new MockPlatformHost(createCapableWindow: true);
            bool? observedSnapLayout = null;
            (int MaxWidth, int MaxHeight) observedMaxSize = (0, 0);

            MacDesktopApp.Create()
                .UseHost(capableHost)
                .UseTitle("V07-RC4 Builder Parity")
                .UseSize(960, 640)
                .WithMaxWindowSize(1500, 920)
                .WithSnapLayoutHitTest(false)
                .UseContent(new MacBorder())
                .ConfigureWindow((root, window) =>
                {
                    observedSnapLayout = root.EnableSnapLayoutHitTest;
                    observedMaxSize = MacWindowManager.GetMaxWindowSize(window);
                })
                .Run();

            Assert.Equal(1, capableHost.RunCount);
            Assert.NotNull(observedSnapLayout);
            Assert.False(observedSnapLayout!.Value);
            Assert.Equal((1500, 920), observedMaxSize);

            // 2. Repeated WithMaxWindowSize calls use latest clamped values and WithSnapLayoutHitTest(true) re-enables
            var clampedHost = new MockPlatformHost(createCapableWindow: true);
            bool? secondSnapLayout = null;
            (int MaxWidth, int MaxHeight) secondMaxSize = (0, 0);

            MacDesktopApp.Create()
                .UseHost(clampedHost)
                .WithMaxWindowSize(1800, 1000)
                .WithMaxWindowSize(-40, 840)
                .WithSnapLayoutHitTest(true)
                .UseContent(new MacBorder())
                .ConfigureWindow((root, window) =>
                {
                    secondSnapLayout = root.EnableSnapLayoutHitTest;
                    secondMaxSize = MacWindowManager.GetMaxWindowSize(window);
                })
                .Run();

            Assert.Equal(1, clampedHost.RunCount);
            Assert.NotNull(secondSnapLayout);
            Assert.True(secondSnapLayout!.Value);
            Assert.Equal((0, 840), secondMaxSize);

            // 3. Unsupported window without IWindowSizeConstraintsCapability safely ignores WithMaxWindowSize
            var unsupportedHost = new MockPlatformHost(createCapableWindow: false);
            bool configuratorExecuted = false;

            MacDesktopApp.Create()
                .UseHost(unsupportedHost)
                .WithMaxWindowSize(1280, 720)
                .WithSnapLayoutHitTest(false)
                .UseContent(new MacBorder())
                .ConfigureWindow((root, window) =>
                {
                    configuratorExecuted = true;
                    Assert.False(root.EnableSnapLayoutHitTest);
                    Assert.Equal((0, 0), MacWindowManager.GetMaxWindowSize(window));
                })
                .Run();

            Assert.True(configuratorExecuted);
            Assert.Equal(1, unsupportedHost.RunCount);
        }
        finally
        {
            MacConfig.LiquidGlassRefractionEnabled = savedRefractionEnabled;
            MacConfig.LiquidGlassRefractionStrength = savedRefractionStrength;
            MacConfig.PreferredSubpixelGeometry = savedSubpixelGeometry;
        }
    }

    [Fact]
    public void MacDesktopApp_HeadlessBuildRootAndPlatformRegistration_ApplySeries07FluentOptionsCleanly()
    {
        bool savedRefractionEnabled = MacConfig.LiquidGlassRefractionEnabled;
        float savedRefractionStrength = MacConfig.LiquidGlassRefractionStrength;
        MacSubpixelGeometry savedSubpixelGeometry = MacConfig.PreferredSubpixelGeometry;
        MacTheme savedTheme = MacConfig.Theme;

        try
        {
            // Platform registration is idempotent and binds the active desktop host factory without reflection
            MacDesktopApp.EnsurePlatformRegistered();
            MacDesktopApp.EnsurePlatformRegistered();

            if (PlatformInfo.IsWindows)
            {
                using IPlatformHost? host = MacPlatformRegistry.TryCreateWin32Host();
                Assert.IsType<Win32PlatformHost>(host);
            }
            else if (PlatformInfo.IsLinux)
            {
                using IPlatformHost? host = MacPlatformRegistry.TryCreateLinuxHost();
                Assert.IsType<LinuxPlatformHost>(host);
            }

            MacAppBuilder first = MacDesktopApp.Create();
            MacAppBuilder second = MacDesktopApp.Create();
            Assert.NotSame(first, second);

            MacWindowRoot root = first
                .UseTitle("Series 0.7 Headless")
                .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Purple)
                .WithMaxWindowSize(1600, 960)
                .WithSnapLayoutHitTest(true)
                .WithLiquidGlassRefraction(enabled: true, strength: 0.55f)
                .WithPreferredSubpixelGeometry(MacSubpixelGeometry.RgbHorizontal)
                .UseContent(new MacLabel("Series 0.7 Freeze"))
                .BuildRoot(out IDisposable binding);

            using (binding)
            {
                Assert.True(root.Theme.IsDark);
                Assert.True(root.Theme.IsLiquidGlass);
                Assert.Equal(MacAccentColor.Purple, root.Theme.Accent);
                Assert.True(root.EnableSnapLayoutHitTest);
                Assert.True(MacConfig.LiquidGlassRefractionEnabled);
                Assert.Equal(0.55f, MacConfig.LiquidGlassRefractionStrength);
                Assert.Equal(MacSubpixelGeometry.RgbHorizontal, MacConfig.PreferredSubpixelGeometry);
            }
        }
        finally
        {
            MacConfig.SetTheme(savedTheme);
            MacConfig.LiquidGlassRefractionEnabled = savedRefractionEnabled;
            MacConfig.LiquidGlassRefractionStrength = savedRefractionStrength;
            MacConfig.PreferredSubpixelGeometry = savedSubpixelGeometry;
        }
    }

    // -------------------------------------------------------------------------
    // 4. Self-Healing GPU Fallback Symmetry (Win32 <-> Linux X11)
    // -------------------------------------------------------------------------

    [Fact]
    public void PresenterFactories_IsGpuBackendClassificationAndDefaultOrder_AreSymmetricAcrossWin32AndLinux()
    {
        RenderBackendType[] allBackends =
        {
            RenderBackendType.Auto,
            RenderBackendType.AngleEgl,
            RenderBackendType.Wgl,
            RenderBackendType.Glx,
            RenderBackendType.Egl,
            RenderBackendType.Vulkan,
            RenderBackendType.Software,
            RenderBackendType.WaylandEgl,
            RenderBackendType.WaylandShm
        };

        // Win32PresenterFactory and X11PresenterFactory must agree on EVERY RenderBackendType value
        for (int i = 0; i < allBackends.Length; i++)
        {
            RenderBackendType backend = allBackends[i];
            Assert.Equal(
                Win32PresenterFactory.IsGpuBackend(backend),
                X11PresenterFactory.IsGpuBackend(backend));
        }

        // Explicit GPU vs non-GPU classification invariants
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.AngleEgl));
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Wgl));
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Glx));
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Egl));
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Vulkan));
        Assert.True(Win32PresenterFactory.IsGpuBackend(RenderBackendType.WaylandEgl));

        Assert.False(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Auto));
        Assert.False(Win32PresenterFactory.IsGpuBackend(RenderBackendType.Software));
        Assert.False(Win32PresenterFactory.IsGpuBackend(RenderBackendType.WaylandShm));

        // Default backend chains always terminate with Software fallback and honor EnableVulkan symmetrically
        var defaultOptions = new MacPlatformOptions();
        IReadOnlyList<RenderBackendType> win32DefaultOrder = Win32PresenterFactory.GetDefaultOrder(defaultOptions);
        IReadOnlyList<RenderBackendType> x11DefaultOrder = X11PresenterFactory.GetDefaultOrder(defaultOptions);

        Assert.Equal(RenderBackendType.Software, win32DefaultOrder[win32DefaultOrder.Count - 1]);
        Assert.Equal(RenderBackendType.Software, x11DefaultOrder[x11DefaultOrder.Count - 1]);
        Assert.DoesNotContain(RenderBackendType.Vulkan, win32DefaultOrder);
        Assert.DoesNotContain(RenderBackendType.Vulkan, x11DefaultOrder);

        var vulkanOptions = new MacPlatformOptions { EnableVulkan = true };
        IReadOnlyList<RenderBackendType> win32VulkanOrder = Win32PresenterFactory.GetDefaultOrder(vulkanOptions);
        IReadOnlyList<RenderBackendType> x11VulkanOrder = X11PresenterFactory.GetDefaultOrder(vulkanOptions);

        Assert.Contains(RenderBackendType.Vulkan, win32VulkanOrder);
        Assert.Contains(RenderBackendType.Vulkan, x11VulkanOrder);
        Assert.Equal(RenderBackendType.Software, win32VulkanOrder[win32VulkanOrder.Count - 1]);
        Assert.Equal(RenderBackendType.Software, x11VulkanOrder[x11VulkanOrder.Count - 1]);
    }

    [Fact]
    public void PresenterFactories_SelfHealingSoftwareRecovery_ProducesRenderablePresentersAndSymmetricTelemetry()
    {
        const int widthPx = 192;
        const int heightPx = 128;
        const string win32LossReason = "V07-RC4 Parity: DXGI TDR context reset";
        const string x11LossReason = "V07-RC4 Parity: GLX/EGL context reset";

        long win32TransitionsBefore = Win32PresenterFactory.TotalFallbackTransitions;
        long x11TransitionsBefore = X11PresenterFactory.TotalFallbackTransitions;

        var (win32Presenter, win32Diagnostics) = Win32PresenterFactory.RecoverPresenter(
            hwnd: IntPtr.Zero,
            pixelWidth: widthPx,
            pixelHeight: heightPx,
            options: new MacPlatformOptions(),
            preferDirectComposition: false,
            forceSoftwareFallback: true,
            lossReason: win32LossReason,
            lostBackend: RenderBackendType.AngleEgl);

        var (x11Presenter, x11Diagnostics) = X11PresenterFactory.RecoverPresenter(
            display: IntPtr.Zero,
            window: IntPtr.Zero,
            visualInfo: IntPtr.Zero,
            pixelWidth: widthPx,
            pixelHeight: heightPx,
            options: new MacPlatformOptions(),
            forceSoftwareFallback: true,
            lossReason: x11LossReason,
            lostBackend: RenderBackendType.Egl);

        using (win32Presenter)
        using (x11Presenter)
        {
            AssertRecoveredSoftwarePresenter(
                win32Presenter,
                win32Diagnostics,
                RenderBackendType.AngleEgl,
                win32LossReason,
                widthPx,
                heightPx);

            AssertRecoveredSoftwarePresenter(
                x11Presenter,
                x11Diagnostics,
                RenderBackendType.Egl,
                x11LossReason,
                widthPx,
                heightPx);

            Assert.True(Win32PresenterFactory.TotalFallbackTransitions > win32TransitionsBefore);
            Assert.True(X11PresenterFactory.TotalFallbackTransitions > x11TransitionsBefore);
            Assert.False(string.IsNullOrWhiteSpace(Win32PresenterFactory.LastFallbackReason));
            Assert.False(string.IsNullOrWhiteSpace(X11PresenterFactory.LastFallbackReason));
        }
    }

    // -------------------------------------------------------------------------
    // 5. Cross-Platform Multi-Monitor Contract Parity
    // -------------------------------------------------------------------------

    [Fact]
    public void ScreenProviders_Win32X11AndWayland_ShareIMacScreenProviderContractAndSafeOfflineQueries()
    {
        using var emptyWaylandManager = new WaylandOutputManager();

        IMacScreenProvider win32Provider = new Win32ScreenProvider();
        IMacScreenProvider x11Provider = new X11ScreenProvider(() => IntPtr.Zero);
        IMacScreenProvider waylandProvider = new WaylandScreenProvider(emptyWaylandManager);

        // Zero native handle queries return null safely across all three providers
        Assert.Null(win32Provider.GetScreenFromWindow(IntPtr.Zero));
        Assert.Null(x11Provider.GetScreenFromWindow(IntPtr.Zero));
        Assert.Null(waylandProvider.GetScreenFromWindow(IntPtr.Zero));

        // Non-finite coordinates never throw on any provider
        var nanPoint = new MacPoint(float.NaN, 100f);
        var infPoint = new MacPoint(100f, float.PositiveInfinity);
        Assert.Null(win32Provider.GetScreenFromPoint(nanPoint));
        Assert.Null(win32Provider.GetScreenFromPoint(infPoint));
        Assert.Null(waylandProvider.GetScreenFromPoint(nanPoint));
        Assert.Null(waylandProvider.GetScreenFromPoint(infPoint));
        _ = x11Provider.GetScreenFromPoint(nanPoint);
        _ = x11Provider.GetScreenFromPoint(infPoint);

        // GetAllScreens never returns null and enforces cross-OS empty guarantees
        IReadOnlyList<MacScreenInfo> win32Screens = win32Provider.GetAllScreens();
        IReadOnlyList<MacScreenInfo> x11Screens = x11Provider.GetAllScreens();
        IReadOnlyList<MacScreenInfo> waylandScreens = waylandProvider.GetAllScreens();

        Assert.NotNull(win32Screens);
        Assert.NotNull(x11Screens);
        Assert.NotNull(waylandScreens);
        Assert.Empty(waylandScreens);

        if (!PlatformInfo.IsWindows)
        {
            Assert.Empty(win32Screens);
            Assert.Null(win32Provider.GetScreenFromPoint(new MacPoint(100f, 100f)));
        }

        if (!PlatformInfo.IsLinux)
        {
            Assert.Empty(x11Screens);
            Assert.Null(x11Provider.GetScreenFromPoint(new MacPoint(100f, 100f)));
        }

        // MacScreen facade guarantees a valid non-empty fallback when bound to an empty provider
        MacScreen.RegisterProvider(waylandProvider);
        try
        {
            MacScreenInfo fallbackPrimary = MacScreen.PrimaryScreen;
            Assert.NotNull(fallbackPrimary);
            Assert.True(fallbackPrimary.IsPrimary);
            Assert.True(fallbackPrimary.Bounds.Width > 0f);
            Assert.True(fallbackPrimary.Bounds.Height > 0f);
            Assert.True(fallbackPrimary.DpiScale > 0f);
            Assert.True(fallbackPrimary.RefreshRateHz > 0);
        }
        finally
        {
            MacScreen.RegisterProvider(null);
        }
    }

    [Fact]
    public void ScreenProviders_DeterministicNormalizationHelpers_ProduceConsistentDpiAndRefreshMetrics()
    {
        // Win32 DPI normalization
        Assert.Equal(1f, Win32ScreenProvider.NormalizeMonitorDpiScale(96u));
        Assert.Equal(1.5f, Win32ScreenProvider.NormalizeMonitorDpiScale(144u));
        Assert.Equal(2f, Win32ScreenProvider.NormalizeMonitorDpiScale(192u));
        Assert.Equal(1f, Win32ScreenProvider.NormalizeMonitorDpiScale(0u));
        Assert.Equal(1f, Win32ScreenProvider.NormalizeMonitorDpiScale(961u));

        // X11 XRandR per-mode refresh rate calculation
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(148_500_000UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u));
        Assert.Equal(144, X11ScreenProvider.ComputeModeRefreshRateHz(325_080_000UL, hTotal: 2080, vTotal: 1085, modeFlags: 0u));
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(74_250_000UL, hTotal: 2200, vTotal: 1125, modeFlags: X11Native.RR_Interlace));
        Assert.Equal(60, X11ScreenProvider.ComputeModeRefreshRateHz(0UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u));

        // Wayland fractional scale & simulated multi-monitor provider parity
        Assert.Equal(1.5f, WaylandProtocolExtensions.FractionalScaleToFloat(180u));
        using var outputManager = new WaylandOutputManager();
        outputManager.RegisterSimulatedOutput(new WaylandOutputInfo(
            globalName: 7u,
            name: "DP-1",
            description: "Primary 4K 144Hz",
            x: 0,
            y: 0,
            physicalWidthPx: 3840,
            physicalHeightPx: 2160,
            integerScale: 2,
            fractionalScale: 1.5f,
            refreshRateHz: 144f,
            isPrimary: true));

        var waylandProvider = new WaylandScreenProvider(outputManager);
        MacScreenInfo screen = Assert.Single(waylandProvider.GetAllScreens());
        Assert.Equal("DP-1", screen.DeviceName);
        Assert.True(screen.IsPrimary);
        Assert.Equal(1.5f, screen.DpiScale);
        Assert.Equal(144, screen.RefreshRateHz);
        Assert.Equal(new MacSize(2560f, 1440f), screen.LogicalSize);

        // MacScreenInfo itself normalizes invalid DPI and refresh rates identically for all providers
        var sanitized = new MacScreenInfo("Fallback", new MacRect(0f, 0f, 1920f, 1080f), new MacRect(0f, 0f, 1920f, 1040f), float.NaN, -30, true);
        Assert.Equal(1f, sanitized.DpiScale);
        Assert.Equal(60, sanitized.RefreshRateHz);
        Assert.Equal(new MacSize(1920f, 1080f), sanitized.LogicalSize);
    }

    // -------------------------------------------------------------------------
    // 6. Cross-Platform Theme, Tray & File Dialog Contract Parity
    // -------------------------------------------------------------------------

    [Fact]
    public void SystemThemeProviders_Win32AndLinux_EnforceOfflineLifecycleInvariantsAndPureThemeParsers()
    {
        using var win32Theme = new Win32SystemThemeProvider();
        using var linuxTheme = new LinuxSystemThemeProvider();

        IMacSystemThemeProvider win32Iface = win32Theme;
        IMacSystemThemeProvider linuxIface = linuxTheme;

        // Symmetric null callback guards
        Assert.Throws<ArgumentNullException>(() => win32Iface.StartWatching(null!));
        Assert.Throws<ArgumentNullException>(() => linuxIface.StartWatching(null!));

        // Safe offline theme detection across both platforms
        MacThemeMode win32Detected = win32Iface.DetectSystemThemeMode();
        MacThemeMode linuxDetected = linuxIface.DetectSystemThemeMode();
        Assert.True(win32Detected == MacThemeMode.Light || win32Detected == MacThemeMode.Dark);
        Assert.True(linuxDetected == MacThemeMode.Light || linuxDetected == MacThemeMode.Dark);

        if (!PlatformInfo.IsWindows)
        {
            Assert.Equal(MacThemeMode.Light, win32Detected);
            Assert.False(win32Theme.IsHighContrastEnabled());
            Assert.Null(win32Theme.QuerySystemAccentColor());
        }

        if (!PlatformInfo.IsLinux)
        {
            Assert.Equal(MacThemeMode.Light, linuxDetected);
            Assert.False(linuxTheme.IsWatching);
        }

        // Pure deterministic theme & accent parsers
        Assert.Equal(MacThemeMode.Dark, Win32SystemThemeProvider.InterpretAppsUseLightThemeValue(0));
        Assert.Equal(MacThemeMode.Light, Win32SystemThemeProvider.InterpretAppsUseLightThemeValue(1));
        Assert.Equal(MacAccentColor.Blue, Win32SystemThemeProvider.MapWindowsAccentToMacAccent(MacColor.FromHex("#0078D7")));
        Assert.Equal(MacAccentColor.Red, Win32SystemThemeProvider.MapWindowsAccentToMacAccent(MacColor.FromHex("#E81123")));
        Assert.Equal(MacAccentColor.Green, Win32SystemThemeProvider.MapWindowsAccentToMacAccent(MacColor.FromHex("#107C10")));
        Assert.Equal(MacAccentColor.Graphite, Win32SystemThemeProvider.MapWindowsAccentToMacAccent(MacColor.FromHex("#808080")));

        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.InterpretPortalColorScheme(1u));
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.InterpretPortalColorScheme(2u));
        Assert.Null(LinuxSystemThemeProvider.InterpretPortalColorScheme(0u));
        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode("[Colors:Window]\nBackgroundNormal=35,38,41\n"));
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode("[Colors:Window]\nBackgroundNormal=239,240,241\n"));
        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseGtkThemeMode("Adwaita:dark"));
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.ParseGtkThemeMode("Breeze-Light"));
        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseGSettingsColorScheme("'prefer-dark'"));
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.ParseGSettingsColorScheme("'prefer-light'"));

        // Idempotent StopWatching & Dispose without starting live watcher threads
        win32Iface.StopWatching();
        win32Iface.StopWatching();
        win32Iface.Dispose();
        win32Iface.Dispose();

        linuxIface.StopWatching();
        linuxIface.StopWatching();
        linuxIface.Dispose();
        linuxIface.Dispose();
        Assert.False(linuxTheme.IsWatching);
    }

    [Fact]
    public void TrayIcons_Win32AndLinux_EnforceOfflineInvariantsAndPureGeometryPixelHelpers()
    {
        using var win32Tray = new Win32TrayIcon();
        using var linuxTray = new LinuxTrayIcon();

        IMacTrayIconBackend win32Iface = win32Tray;
        IMacTrayIconBackend linuxIface = linuxTray;

        // Initial offline state invariants (never calling Show() on a live desktop)
        Assert.Equal(PlatformInfo.IsWindows, win32Iface.IsSupported);
        Assert.False(win32Iface.IsVisible);
        Assert.Equal(IntPtr.Zero, win32Tray.OwnerWindowHandle);

        Assert.Equal(LinuxTrayBackendKind.None, linuxTray.ActiveBackend);
        Assert.False(linuxIface.IsVisible);
        Assert.False(linuxTray.IsDocked);
        Assert.Equal(IntPtr.Zero, linuxTray.OwnerWindowHandle);

        if (!PlatformInfo.IsLinux)
            Assert.False(linuxIface.IsSupported);

        // Pure Win32 tray menu work-area clamping
        var workArea = new MacRect(0f, 0f, 1920f, 1040f);
        var menuSize = new MacSize(220f, 180f);
        Assert.Equal(
            new MacPoint(1700f, 860f),
            Win32TrayIcon.ComputeClampedTrayMenuPoint(new MacPoint(1890f, 1030f), workArea, menuSize));
        Assert.Equal(
            new MacPoint(640f, 400f),
            Win32TrayIcon.ComputeClampedTrayMenuPoint(new MacPoint(640f, 400f), workArea, menuSize));

        // Pure Linux D-Bus SNI pixel swizzle, object paths & backend selection priority
        byte[] bgra = { 0x11, 0x22, 0x33, 0xFF, 0xAA, 0xBB, 0xCC, 0x80 };
        byte[] expectedSniArgb = { 0xFF, 0x33, 0x22, 0x11, 0x80, 0xCC, 0xBB, 0xAA };
        Assert.Equal(expectedSniArgb, LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(bgra, width: 2, height: 1));
        Assert.Empty(LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(bgra, width: 0, height: 1));

        Assert.Equal("/StatusNotifierItem", LinuxTrayIcon.BuildSniObjectPath(1));
        Assert.Equal("/org/macuisharp/StatusNotifierItem/3", LinuxTrayIcon.BuildSniObjectPath(3));
        Assert.Equal("/MenuBar", LinuxTrayIcon.BuildDbusMenuObjectPath(1));
        Assert.Equal(LinuxTrayBackendKind.StatusNotifierItem, LinuxTrayIcon.DetectAvailableTrayBackend(hasDbusWatcher: true, hasXEmbedTrayOwner: true));
        Assert.Equal(LinuxTrayBackendKind.XEmbed, LinuxTrayIcon.DetectAvailableTrayBackend(hasDbusWatcher: false, hasXEmbedTrayOwner: true));
        Assert.Equal(LinuxTrayBackendKind.None, LinuxTrayIcon.DetectAvailableTrayBackend(hasDbusWatcher: false, hasXEmbedTrayOwner: false));

        // Idempotent Hide & Dispose
        win32Iface.Hide();
        win32Iface.Dispose();
        win32Iface.Dispose();
        Assert.False(win32Iface.IsVisible);

        linuxIface.Hide();
        linuxIface.Dispose();
        linuxIface.Dispose();
        Assert.False(linuxIface.IsVisible);
        Assert.False(linuxIface.IsSupported);
    }

    [Fact]
    public void FileDialogProviders_Win32AndLinux_EnforceNullGuardsCrossOsCancelAndPureFilterUriHelpers()
    {
        IMacFileDialogProvider win32Dialogs = new Win32FileDialogProvider();
        IMacFileDialogProvider linuxDialogs = new LinuxFileDialogProvider();

        // Symmetric null-argument guards on all 3 methods across both providers
        Assert.Throws<ArgumentNullException>(() => win32Dialogs.ShowOpenFileDialog(null!));
        Assert.Throws<ArgumentNullException>(() => win32Dialogs.ShowSaveFileDialog(null!));
        Assert.Throws<ArgumentNullException>(() => win32Dialogs.ShowFolderPickerDialog(null!));

        Assert.Throws<ArgumentNullException>(() => linuxDialogs.ShowOpenFileDialog(null!));
        Assert.Throws<ArgumentNullException>(() => linuxDialogs.ShowSaveFileDialog(null!));
        Assert.Throws<ArgumentNullException>(() => linuxDialogs.ShowFolderPickerDialog(null!));

        // Cross-OS offline cancellation (never launches live native dialogs on the matching OS)
        if (!PlatformInfo.IsWindows)
        {
            MacFileDialogResult openResult = win32Dialogs.ShowOpenFileDialog(new MacOpenFileOptions());
            MacFileDialogResult saveResult = win32Dialogs.ShowSaveFileDialog(new MacSaveFileOptions());
            MacFileDialogResult folderResult = win32Dialogs.ShowFolderPickerDialog(new MacFolderPickerOptions());

            Assert.False(openResult.Confirmed);
            Assert.Empty(openResult.Paths);
            Assert.False(saveResult.Confirmed);
            Assert.Empty(saveResult.Paths);
            Assert.False(folderResult.Confirmed);
            Assert.Empty(folderResult.Paths);
        }

        if (!PlatformInfo.IsLinux)
        {
            MacFileDialogResult openResult = linuxDialogs.ShowOpenFileDialog(new MacOpenFileOptions());
            MacFileDialogResult saveResult = linuxDialogs.ShowSaveFileDialog(new MacSaveFileOptions());
            MacFileDialogResult folderResult = linuxDialogs.ShowFolderPickerDialog(new MacFolderPickerOptions());

            Assert.False(openResult.Confirmed);
            Assert.Empty(openResult.Paths);
            Assert.False(saveResult.Confirmed);
            Assert.Empty(saveResult.Paths);
            Assert.False(folderResult.Confirmed);
            Assert.Empty(folderResult.Paths);
        }

        // Pure Win32 COM filter specs & null-delimited buffer parser
        var filters = new[]
        {
            new MacFileDialogFilter("Images", "png", ".jpg", "*.PNG")
        };
        var comSpec = Assert.Single(Win32FileDialogProvider.BuildComFilterSpecs(filters));
        Assert.Equal("Images (*.png;*.jpg)", comSpec.DisplayName);
        Assert.Equal("*.png;*.jpg", comSpec.Spec);
        Assert.Equal("Images (*.png;*.jpg)\0*.png;*.jpg\0\0", Win32FileDialogProvider.BuildFilterString(filters));

        var defaultSpec = Assert.Single(Win32FileDialogProvider.BuildComFilterSpecs(null));
        Assert.Equal("All Files (*.*)", defaultSpec.DisplayName);
        Assert.Equal("*.*", defaultSpec.Spec);

        IReadOnlyList<string> multiParsed = Win32FileDialogProvider.ParseOpenFileBuffer("C:\\Docs\0a.md\0b.png\0\0");
        Assert.Equal(2, multiParsed.Count);
        Assert.Equal("C:\\Docs\\a.md", multiParsed[0]);
        Assert.Equal("C:\\Docs\\b.png", multiParsed[1]);

        // Pure Linux XDG Desktop Portal response & overwrite-safe save args helpers
        const string portalOk =
            "/org/freedesktop/portal/desktop/request/1_5/macui_1: " +
            "org.freedesktop.portal.Request.Response " +
            "(uint32 0, {'uris': <['file:///tmp/Series%200.7.md']>})";
        string decodedPath = Assert.Single(LinuxFileDialogProvider.ParsePortalResponseUris(portalOk));
        Assert.Equal("/tmp/Series 0.7.md", decodedPath);

        const string portalCancelled =
            "/org/freedesktop/portal/desktop/request/1_5/macui_2: " +
            "org.freedesktop.portal.Request.Response (uint32 1, @a{sv} {})";
        Assert.Empty(LinuxFileDialogProvider.ParsePortalResponseUris(portalCancelled));

        var saveOptions = new MacSaveFileOptions
        {
            Title = "Save Parity Report",
            SuggestedFileName = "report",
            DefaultExtension = "md"
        };
        IReadOnlyList<string> zenity3Args = LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs("zenity", saveOptions, includeZenityConfirmOverwrite: true);
        IReadOnlyList<string> zenity4Args = LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs("zenity", saveOptions, includeZenityConfirmOverwrite: false);
        IReadOnlyList<string> kdialogArgs = LinuxFileDialogProvider.BuildSaveOverwriteSafeArgs("kdialog", saveOptions, includeZenityConfirmOverwrite: true);

        Assert.Contains("--confirm-overwrite", zenity3Args);
        Assert.DoesNotContain("--overwrite", zenity3Args);
        Assert.DoesNotContain("--confirm-overwrite", zenity4Args);
        Assert.DoesNotContain("--overwrite", zenity4Args);
        Assert.Contains("--getsavefilename", kdialogArgs);
        Assert.DoesNotContain("--overwrite", kdialogArgs);
        Assert.True(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("3.44.0"));
        Assert.False(LinuxFileDialogProvider.ParseZenitySupportsConfirmOverwrite("4.0.2"));
    }

    // -------------------------------------------------------------------------
    // Helpers & Minimal Headless Test Doubles
    // -------------------------------------------------------------------------

    private static MacImageSource CreateTestBadge(string name) =>
        MacImageSource.CreateGradientBitmap(
            16,
            16,
            MacColor.FromHex("#34C759"),
            MacColor.FromHex("#0A84FF"),
            name);

    private static void AssertRecoveredSoftwarePresenter(
        ISurfacePresenter presenter,
        BackendSelectionResult diagnostics,
        RenderBackendType expectedLostBackend,
        string expectedLossReason,
        int pixelWidth,
        int pixelHeight)
    {
        Assert.Equal(RenderBackendType.Software, presenter.BackendType);
        Assert.Contains(expectedLossReason, presenter.RendererDescription, StringComparison.Ordinal);

        Assert.Equal(RenderBackendType.Software, diagnostics.SelectedBackend);
        Assert.Equal(2, diagnostics.Attempts.Count);
        Assert.Equal(expectedLostBackend, diagnostics.Attempts[0].Backend);
        Assert.False(diagnostics.Attempts[0].Succeeded);
        Assert.Equal(expectedLossReason, diagnostics.Attempts[0].Reason);
        Assert.Equal(RenderBackendType.Software, diagnostics.Attempts[1].Backend);
        Assert.True(diagnostics.Attempts[1].Succeeded);

        IRetainedSurfaceCapability retained = Assert.IsAssignableFrom<IRetainedSurfaceCapability>(presenter);
        Assert.True(retained.SupportsPreservedBackBuffer);
        Assert.False(retained.IsRetainedGpuLayerActive);
        Assert.Equal(0L, retained.GpuResourceCacheBytes);

        Assert.IsAssignableFrom<IDirtyRectPresentCapability>(presenter);

        IMacCanvas? canvas = presenter.BeginFrame(pixelWidth, pixelHeight, 1f);
        Assert.NotNull(canvas);
        presenter.EndFrame();
    }

    private sealed class MockPlatformHost : IPlatformHost
    {
        private readonly bool _createCapableWindow;

        public MockPlatformHost(bool createCapableWindow)
        {
            _createCapableWindow = createCapableWindow;
        }

        public string PlatformName => "Series07ParityMockHost";
        public int RunCount { get; private set; }
        public MacWindowOptions? LastWindowOptions { get; private set; }

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        {
            LastWindowOptions = windowOptions;
            if (_createCapableWindow)
            {
                return new CapableMockWindow
                {
                    Title = windowOptions.Title,
                    ClientSize = new MacSize(windowOptions.Width, windowOptions.Height),
                    MaxWidth = windowOptions.MaxWidth,
                    MaxHeight = windowOptions.MaxHeight
                };
            }

            return new BasicUnsupportedMockWindow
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
        }
    }

    private class BasicUnsupportedMockWindow : IPlatformWindow
    {
        private Action? _closed;

        public IntPtr NativeHandle => IntPtr.Zero;
        public MacSize ClientSize { get; set; } = new(800f, 600f);
        public float DpiScale => 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public bool SupportsPerPixelTransparency => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "Series07MockSoftware";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "Series07MockSoftware", Array.Empty<BackendAttemptRecord>());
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

        public void Close()
        {
            Action? handler = _closed;
            handler?.Invoke();
        }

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

        public event Action? Closed
        {
            add => _closed += value;
            remove => _closed -= value;
        }
    }

    private sealed class CapableMockWindow :
        BasicUnsupportedMockWindow,
        IWindowAttentionCapability,
        IWindowSizeConstraintsCapability
    {
        public int FlashCallCount { get; private set; }
        public MacWindowFlashMode LastFlashMode { get; private set; }
        public int LastFlashCount { get; private set; }

        public int OverlayCallCount { get; private set; }
        public MacImageSource? LastOverlayIcon { get; private set; }
        public string? LastOverlayDescription { get; private set; }

        public int MaxWidth { get; set; }
        public int MaxHeight { get; set; }

        public void FlashWindow(MacWindowFlashMode mode = MacWindowFlashMode.UntilForeground, int count = 3)
        {
            FlashCallCount++;
            LastFlashMode = mode;
            LastFlashCount = count;
        }

        public void SetTaskbarOverlayIcon(MacImageSource? badgeIcon, string? description = null)
        {
            OverlayCallCount++;
            LastOverlayIcon = badgeIcon;
            LastOverlayDescription = description;
        }

        public void ForceRawMaxSize(int rawWidth, int rawHeight)
        {
            MaxWidth = rawWidth;
            MaxHeight = rawHeight;
        }
    }
}
