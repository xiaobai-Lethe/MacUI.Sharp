using System.Runtime.CompilerServices;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Linux;
#if !NET8_0_OR_GREATER
using MacUI.Sharp.Platform;
#endif
using MacUI.Sharp.Win32;

namespace MacUI.Sharp.Desktop;

#if NET8_0_OR_GREATER
internal static class DesktopPlatformModuleInitializer
{
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        MacDesktopApp.EnsurePlatformRegistered();
    }
}
#endif

/// <summary>
/// Convenience entry point for the single-install <c>MacUI.Sharp.Desktop</c> metapackage,
/// providing reflection-free, NativeAOT-ready platform registration for Windows (Win32) and Linux (X11/Wayland).
/// </summary>
public static class MacDesktopApp
{
    private static readonly object RegistrationSync = new();
    private static volatile bool _platformRegistered;

    /// <summary>
    /// Creates a new <see cref="MacAppBuilder"/> preconfigured with the active desktop platform host
    /// (<c>Win32</c> on Windows, <c>X11/Wayland</c> on Linux) without runtime reflection.
    /// </summary>
    /// <returns>
    /// A new <see cref="MacAppBuilder"/> bound to the native desktop platform host for the current operating system.
    /// </returns>
    /// <exception cref="PlatformNotSupportedException">
    /// Thrown when the current operating system is neither Windows nor Linux.
    /// </exception>
    /// <remarks>
    /// This method is thread-safe and idempotent with respect to global platform host registration;
    /// each invocation returns a fresh, independent <see cref="MacAppBuilder"/> instance.
    /// </remarks>
    public static MacAppBuilder Create() => MacApp.Create().UseDesktopPlatform();

    /// <summary>
    /// Creates a new <see cref="MacAppBuilder"/> preconfigured with the active desktop platform host
    /// (<c>Win32</c> on Windows, <c>X11/Wayland</c> on Linux) and the built-in in-app DevTools inspector overlay enabled.
    /// </summary>
    /// <param name="toggleKey">
    /// Keyboard key used to toggle the DevTools inspector overlay (defaults to <see cref="MacKey.F12"/>).
    /// </param>
    /// <param name="configure">
    /// Optional callback invoked to customize <see cref="MacDevToolsOptions"/> before windows are built.
    /// </param>
    /// <returns>
    /// A new <see cref="MacAppBuilder"/> bound to the native desktop platform host for the current operating system
    /// with DevTools enabled.
    /// </returns>
    /// <exception cref="PlatformNotSupportedException">
    /// Thrown when the current operating system is neither Windows nor Linux.
    /// </exception>
    public static MacAppBuilder UseDevTools(
        MacKey toggleKey = MacKey.F12,
        Action<MacDevToolsOptions>? configure = null) =>
        Create().UseDevTools(toggleKey, configure);

    /// <summary>
    /// Explicitly registers the native desktop platform host factory for the current OS
    /// in <see cref="MacPlatformRegistry"/> and <see cref="MacApp"/> without runtime reflection.
    /// </summary>
    /// <remarks>
    /// This method is thread-safe and idempotent; repeated or concurrent calls perform platform
    /// host registration at most once. On .NET 8 and later, direct <c>OperatingSystem.IsWindows()</c>
    /// and <c>OperatingSystem.IsLinux()</c> checks allow ILLink and NativeAOT to constant-fold the
    /// target OS and completely strip the unused platform backend assembly.
    /// </remarks>
    public static void EnsurePlatformRegistered()
    {
        if (_platformRegistered)
            return;

        lock (RegistrationSync)
        {
            if (_platformRegistered)
                return;

#if NET8_0_OR_GREATER
            if (OperatingSystem.IsWindows())
            {
                RegisterWin32Platform();
            }
            else if (OperatingSystem.IsLinux())
            {
                RegisterLinuxPlatform();
            }
#else
            if (PlatformInfo.IsWindows)
            {
                RegisterWin32Platform();
            }
            else if (PlatformInfo.IsLinux)
            {
                RegisterLinuxPlatform();
            }
#endif

            _platformRegistered = true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegisterWin32Platform()
    {
        MacPlatformRegistry.RegisterWin32HostFactory(CreateWin32Host);
        MacApp.RegisterWindowsHostFactory(CreateWin32Host, SyncWin32DarkTitleBar);
    }

    private static IPlatformHost CreateWin32Host() => new Win32PlatformHost();

    private static void SyncWin32DarkTitleBar(IPlatformWindow window, bool isDark)
    {
        if (window is Win32Window win32Window)
            win32Window.SetDarkTitleBarHint(isDark);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegisterLinuxPlatform()
    {
        MacPlatformRegistry.RegisterLinuxHostFactory(CreateLinuxHost);
        MacApp.RegisterLinuxHostFactory(CreateLinuxHost);
    }

    private static IPlatformHost CreateLinuxHost() => new LinuxPlatformHost();
}

/// <summary>
/// NativeAOT-friendly fluent extensions for automatically binding the active desktop platform host
/// (<see cref="Win32PlatformHost"/> on Windows, <see cref="LinuxPlatformHost"/> on Linux) and configuring
/// desktop window, optical Liquid Glass, subpixel rendering, and in-app DevTools options onto <see cref="MacAppBuilder"/>.
/// </summary>
public static class MacDesktopExtensions
{
    private static readonly ConditionalWeakTable<MacAppBuilder, DesktopBuilderState> BuilderStates = new();
    private static readonly ConditionalWeakTable<MacAppBuilder, DesktopBuilderState>.CreateValueCallback CreateBuilderStateCallback =
        static _ => new DesktopBuilderState();

    /// <summary>
    /// Explicitly selects and registers the native desktop platform host for the current OS
    /// (<c>UseWin32()</c> on Windows, <c>UseLinux()</c> on Linux) without reflection,
    /// ensuring full compatibility with NativeAOT and trimmed .NET 8+ deployments as well as .NET Framework 4.8.
    /// </summary>
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Thrown when the current operating system is neither Windows nor Linux.
    /// </exception>
    /// <remarks>
    /// This method is thread-safe and idempotent with respect to global platform host registration.
    /// On .NET 8 and later, direct <c>OperatingSystem.IsWindows()</c> and <c>OperatingSystem.IsLinux()</c>
    /// checks allow ILLink and NativeAOT to completely strip the unused platform backend assembly.
    /// </remarks>
    public static MacAppBuilder UseDesktopPlatform(this MacAppBuilder builder)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        MacDesktopApp.EnsurePlatformRegistered();

#if NET8_0_OR_GREATER
        if (OperatingSystem.IsWindows())
        {
            return UseWin32Platform(builder);
        }
        else if (OperatingSystem.IsLinux())
        {
            return UseLinuxPlatform(builder);
        }
#else
        if (PlatformInfo.IsWindows)
        {
            return UseWin32Platform(builder);
        }
        else if (PlatformInfo.IsLinux)
        {
            return UseLinuxPlatform(builder);
        }
#endif

        throw new PlatformNotSupportedException(
            "MacUI.Sharp.Desktop supports Windows (Win32) and Linux (X11/Wayland). " +
            "Provide a custom platform host via UseHost(...) or UseHostFactory(...).");
    }

    /// <summary>
    /// Configures optional maximum logical window dimensions (<see cref="MacWindowOptions.MaxWidth"/> and
    /// <see cref="MacWindowOptions.MaxHeight"/>) in DIPs for the primary desktop window.
    /// Negative values are clamped to <c>0</c> (unconstrained along that axis).
    /// </summary>
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <param name="maxWidth">
    /// Maximum logical window width in DIPs, or <c>&lt;= 0</c> for unconstrained width.
    /// </param>
    /// <param name="maxHeight">
    /// Maximum logical window height in DIPs, or <c>&lt;= 0</c> for unconstrained height.
    /// </param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <remarks>
    /// Applied both to <see cref="MacWindowOptions"/> prior to native window creation when using
    /// <see cref="MacDesktopApp.Create"/> / <see cref="UseDesktopPlatform"/> and via
    /// <see cref="IWindowSizeConstraintsCapability"/> when the host window supports dynamic runtime size limits.
    /// </remarks>
    public static MacAppBuilder WithMaxWindowSize(this MacAppBuilder builder, int maxWidth, int maxHeight)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        int clampedMaxWidth = Math.Max(0, maxWidth);
        int clampedMaxHeight = Math.Max(0, maxHeight);

        DesktopBuilderState state = GetOrCreateState(builder);
        bool shouldWireConfigurator = false;
        lock (state.Sync)
        {
            state.HasMaxWindowSize = true;
            state.MaxWindowWidth = clampedMaxWidth;
            state.MaxWindowHeight = clampedMaxHeight;
            if (!state.MaxWindowSizeConfiguratorWired)
            {
                state.MaxWindowSizeConfiguratorWired = true;
                shouldWireConfigurator = true;
            }
        }

        if (shouldWireConfigurator)
        {
            builder.ConfigureWindow((_, window) =>
            {
                if (window is not IWindowSizeConstraintsCapability sizeConstraints)
                    return;

                bool hasMaxWindowSize;
                int effectiveMaxWidth;
                int effectiveMaxHeight;
                lock (state.Sync)
                {
                    hasMaxWindowSize = state.HasMaxWindowSize;
                    effectiveMaxWidth = state.MaxWindowWidth;
                    effectiveMaxHeight = state.MaxWindowHeight;
                }

                if (hasMaxWindowSize)
                {
                    sizeConstraints.MaxWidth = effectiveMaxWidth;
                    sizeConstraints.MaxHeight = effectiveMaxHeight;
                }
            });
        }

        return builder;
    }

    /// <summary>
    /// Configures whether the created <see cref="MacWindowRoot"/> enables non-client maximize-button hit-testing
    /// (<see cref="MacWindowRoot.EnableSnapLayoutHitTest"/> / <see cref="MacHitTestResult.MaximizeButton"/>)
    /// for native Windows 11 Snap Layouts flyout support.
    /// </summary>
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <param name="enabled">
    /// <see langword="true"/> to enable Snap Layout maximize-button hit-testing (default <see langword="true"/>);
    /// <see langword="false"/> to keep maximize button handling purely in client coordinates.
    /// </param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    public static MacAppBuilder WithSnapLayoutHitTest(this MacAppBuilder builder, bool enabled = true)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        return builder.ConfigureWindow((root, _) =>
        {
            root.EnableSnapLayoutHitTest = enabled;
        });
    }

    /// <summary>
    /// Configures global Liquid Glass optical edge refraction (<see cref="MacConfig.LiquidGlassRefractionEnabled"/>
    /// and <see cref="MacConfig.LiquidGlassRefractionStrength"/>) for the desktop application.
    /// </summary>
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <param name="enabled">
    /// <see langword="true"/> to enable optical edge refraction and dispersion on Liquid Glass surfaces
    /// (default <see langword="true"/>); <see langword="false"/> to disable it.
    /// </param>
    /// <param name="strength">
    /// Optical refraction strength clamped to <c>[0.0 .. 1.0]</c> by
    /// <see cref="MacConfig.LiquidGlassRefractionStrength"/> (default <c>0.35</c>).
    /// Non-finite values (<see cref="float.NaN"/> or infinity) are ignored.
    /// </param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    public static MacAppBuilder WithLiquidGlassRefraction(
        this MacAppBuilder builder,
        bool enabled = true,
        float strength = 0.35f)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        MacConfig.LiquidGlassRefractionEnabled = enabled;
        MacConfig.LiquidGlassRefractionStrength = strength;
        return builder;
    }

    /// <summary>
    /// Configures the global preferred LCD subpixel geometry hint (<see cref="MacConfig.PreferredSubpixelGeometry"/>)
    /// used for text anti-aliasing on opaque surfaces.
    /// </summary>
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <param name="geometry">The preferred <see cref="MacSubpixelGeometry"/> hint.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    public static MacAppBuilder WithPreferredSubpixelGeometry(
        this MacAppBuilder builder,
        MacSubpixelGeometry geometry)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        MacConfig.PreferredSubpixelGeometry = geometry;
        return builder;
    }

    /// <summary>
    /// Enables the built-in in-app DevTools inspector overlay on every window built by <paramref name="builder"/>,
    /// bound to <paramref name="toggleKey"/> and customized via the optional <paramref name="configure"/> callback.
    /// </summary>
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <param name="toggleKey">
    /// Keyboard key used to toggle the DevTools inspector overlay (defaults to <see cref="MacKey.F12"/>).
    /// </param>
    /// <param name="configure">
    /// Optional callback invoked to customize <see cref="MacDevToolsOptions"/> before windows are built.
    /// </param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    public static MacAppBuilder UseDevTools(
        this MacAppBuilder builder,
        MacKey toggleKey = MacKey.F12,
        Action<MacDevToolsOptions>? configure = null)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        return builder.UseDevTools(toggleKey, configure);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MacAppBuilder UseWin32Platform(MacAppBuilder builder)
    {
        builder.UseWin32();
        DesktopBuilderState state = GetOrCreateState(builder);
        return builder.UseHostFactory(() => WrapDesktopHostIfConfigured(new Win32PlatformHost(), state));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MacAppBuilder UseLinuxPlatform(MacAppBuilder builder)
    {
        builder.UseLinux();
        DesktopBuilderState state = GetOrCreateState(builder);
        return builder.UseHostFactory(() => WrapDesktopHostIfConfigured(new LinuxPlatformHost(), state));
    }

    private static DesktopBuilderState GetOrCreateState(MacAppBuilder builder) =>
        BuilderStates.GetValue(builder, CreateBuilderStateCallback);

    private static IPlatformHost WrapDesktopHostIfConfigured(IPlatformHost innerHost, DesktopBuilderState state)
    {
        bool hasMaxWindowSize;
        int maxWidth;
        int maxHeight;
        lock (state.Sync)
        {
            hasMaxWindowSize = state.HasMaxWindowSize;
            maxWidth = state.MaxWindowWidth;
            maxHeight = state.MaxWindowHeight;
        }

        return hasMaxWindowSize
            ? new MaxWindowSizePlatformHost(innerHost, maxWidth, maxHeight)
            : innerHost;
    }

    private sealed class DesktopBuilderState
    {
        public readonly object Sync = new();
        public bool HasMaxWindowSize;
        public int MaxWindowWidth;
        public int MaxWindowHeight;
        public bool MaxWindowSizeConfiguratorWired;
    }

    private sealed class MaxWindowSizePlatformHost : IPlatformHost
    {
        private readonly IPlatformHost _inner;
        private readonly int _maxWidth;
        private readonly int _maxHeight;
        private int _appliedToMainWindow;

        public MaxWindowSizePlatformHost(IPlatformHost inner, int maxWidth, int maxHeight)
        {
            _inner = inner;
            _maxWidth = maxWidth;
            _maxHeight = maxHeight;
        }

        public string PlatformName => _inner.PlatformName;

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        {
            if (windowOptions == null)
                throw new ArgumentNullException(nameof(windowOptions));

            if (Interlocked.Exchange(ref _appliedToMainWindow, 1) == 0)
            {
                windowOptions.MaxWidth = _maxWidth;
                windowOptions.MaxHeight = _maxHeight;
            }

            return _inner.CreateWindow(windowOptions, platformOptions);
        }

        public void Run(IPlatformWindow mainWindow) => _inner.Run(mainWindow);

        public void RequestExit() => _inner.RequestExit();

        public void PostToUiThread(Action action) => _inner.PostToUiThread(action);

        public void Dispose() => _inner.Dispose();
    }
}
