#if NET8_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
#endif
using System.Reflection;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Facades;

/// <summary>
/// Entry point for creating fluent Avalonia-style desktop application builders (<see cref="MacAppBuilder"/>)
/// and registering platform-native <see cref="IPlatformHost"/> factories for Windows and Linux.
/// </summary>
public static class MacApp
{
    private const string Win32AssemblyName = "MacUI.Sharp.Win32";
    private const string Win32HostTypeName = "MacUI.Sharp.Win32.Win32PlatformHost";
    private const string LinuxAssemblyName = "MacUI.Sharp.Linux";
    private const string LinuxHostTypeName = "MacUI.Sharp.Linux.LinuxPlatformHost";
    private const string MissingPlatformHostMessage =
        "No desktop platform host is registered. In NativeAOT or trimmed builds, install 'MacUI.Sharp.Desktop' and start with MacDesktopApp.Create() (or call .UseDesktopPlatform() / .UseWin32() / .UseLinux()).";

    private static readonly object Sync = new();
    private static Func<IPlatformHost>? _windowsHostFactory;
    private static Action<IPlatformWindow, bool>? _windowsDarkTitleBarSync;
    private static Func<IPlatformHost>? _linuxHostFactory;

    /// <summary>
    /// Creates a new fluent <see cref="MacAppBuilder"/> for configuring and launching a MacUI.Sharp desktop application.
    /// </summary>
    public static MacAppBuilder Create() => new();

    /// <summary>
    /// Registers the factory used to create the native Windows (<c>Win32</c>) platform host
    /// along with an optional callback for synchronizing Windows 11 DWM dark titlebar hints.
    /// </summary>
    public static void RegisterWindowsHostFactory(
        Func<IPlatformHost> factory,
        Action<IPlatformWindow, bool>? darkTitleBarSync = null)
    {
        if (factory == null)
            throw new ArgumentNullException(nameof(factory));

        MacPlatformRegistry.RegisterWin32HostFactory(factory);

        lock (Sync)
        {
            _windowsHostFactory = factory;
            if (darkTitleBarSync != null)
                _windowsDarkTitleBarSync = darkTitleBarSync;
        }
    }

    /// <summary>
    /// Registers the factory used to create the native Linux (<c>X11/Wayland</c>) platform host.
    /// </summary>
    public static void RegisterLinuxHostFactory(Func<IPlatformHost> factory)
    {
        if (factory == null)
            throw new ArgumentNullException(nameof(factory));

        MacPlatformRegistry.RegisterLinuxHostFactory(factory);

        lock (Sync)
            _linuxHostFactory = factory;
    }

    internal static void TrySyncDarkTitleBar(IPlatformWindow? window, bool isDark)
    {
        if (window == null)
            return;

        if (window is IWindowTitleBarThemeCapability themed)
        {
            try
            {
                themed.SetDarkTitleBarHint(isDark);
            }
            catch
            {
                // Non-fatal cosmetic frame hint
            }

            return;
        }

        Action<IPlatformWindow, bool>? sync;
        lock (Sync)
            sync = _windowsDarkTitleBarSync;

        if (sync != null)
        {
            try
            {
                sync(window, isDark);
            }
            catch
            {
                // Non-fatal cosmetic frame hint
            }
        }
    }

    internal static IPlatformHost CreateDefaultPlatformHost()
    {
        if (PlatformInfo.IsWindows)
        {
            IPlatformHost? registered = MacPlatformRegistry.TryCreateWin32Host();
            if (registered != null)
                return registered;

            Func<IPlatformHost>? factory;
            lock (Sync)
                factory = _windowsHostFactory;

            if (factory != null)
                return factory();

#if NET8_0_OR_GREATER
            if (RuntimeFeature.IsDynamicCodeSupported)
            {
                IPlatformHost? discovered = TryCreateHostByReflection(
                    Win32HostTypeName,
                    Win32AssemblyName,
                    out Exception? loadFailure);
                if (discovered != null)
                    return discovered;

                if (loadFailure != null)
                    throw new InvalidOperationException(MissingPlatformHostMessage, loadFailure);
            }

            throw new InvalidOperationException(MissingPlatformHostMessage);
#else
            IPlatformHost? discovered = TryCreateHostByReflection(
                Win32HostTypeName,
                Win32AssemblyName,
                out Exception? loadFailure);
            if (discovered != null)
                return discovered;

            throw loadFailure != null
                ? new InvalidOperationException(MissingPlatformHostMessage, loadFailure)
                : new InvalidOperationException(MissingPlatformHostMessage);
#endif
        }

        if (PlatformInfo.IsLinux)
        {
            IPlatformHost? registered = MacPlatformRegistry.TryCreateLinuxHost();
            if (registered != null)
                return registered;

            Func<IPlatformHost>? factory;
            lock (Sync)
                factory = _linuxHostFactory;

            if (factory != null)
                return factory();

#if NET8_0_OR_GREATER
            if (RuntimeFeature.IsDynamicCodeSupported)
            {
                IPlatformHost? discovered = TryCreateHostByReflection(
                    LinuxHostTypeName,
                    LinuxAssemblyName,
                    out Exception? loadFailure);
                if (discovered != null)
                    return discovered;

                if (loadFailure != null)
                    throw new InvalidOperationException(MissingPlatformHostMessage, loadFailure);
            }

            throw new InvalidOperationException(MissingPlatformHostMessage);
#else
            IPlatformHost? discovered = TryCreateHostByReflection(
                LinuxHostTypeName,
                LinuxAssemblyName,
                out Exception? loadFailure);
            if (discovered != null)
                return discovered;

            throw loadFailure != null
                ? new InvalidOperationException(MissingPlatformHostMessage, loadFailure)
                : new InvalidOperationException(MissingPlatformHostMessage);
#endif
        }

        throw new PlatformNotSupportedException(
            "MacApp.Create().Run() automatically supports Windows (Win32) and Linux (X11/Wayland). " +
            "Provide a custom platform host via UseHost(...) or UseHostFactory(...).");
    }

#if NET8_0_OR_GREATER
    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code",
        Justification = "Only invoked in non-AOT JIT fallback when MacPlatformRegistry has no pre-registered factory.")]
    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2057:Unrecognized value passed to the parameter of method 'System.Type.GetType(String, Boolean)'",
        Justification = "Only invoked in non-AOT JIT fallback when MacPlatformRegistry has no pre-registered factory.")]
    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2072:Target parameter argument does not satisfy 'DynamicallyAccessedMembersAttribute' in call to 'System.Activator.CreateInstance(Type)'",
        Justification = "Only invoked in non-AOT JIT fallback when MacPlatformRegistry has no pre-registered factory.")]
#endif
    private static IPlatformHost? TryCreateHostByReflection(
        string fullTypeName,
        string assemblyName,
        out Exception? loadFailure)
    {
        loadFailure = null;
        Type? hostType = null;

        try
        {
            hostType = Type.GetType(fullTypeName + ", " + assemblyName, throwOnError: false);
        }
        catch (Exception ex)
        {
            loadFailure = ex;
        }

        if (hostType == null)
        {
            Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < loaded.Length; i++)
            {
                AssemblyName? name = loaded[i].GetName();
                if (name != null && string.Equals(name.Name, assemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        hostType = loaded[i].GetType(fullTypeName, throwOnError: false);
                    }
                    catch (Exception ex)
                    {
                        loadFailure = ex;
                    }

                    if (hostType != null)
                    {
                        loadFailure = null;
                        break;
                    }
                }
            }
        }

        if (hostType == null)
        {
            try
            {
                Assembly assembly = Assembly.Load(assemblyName);
                hostType = assembly.GetType(fullTypeName, throwOnError: false);
                loadFailure = null;
            }
            catch (Exception ex)
            {
                loadFailure = ex;
                return null;
            }
        }

        if (hostType == null || !typeof(IPlatformHost).IsAssignableFrom(hostType))
            return null;

        try
        {
            return Activator.CreateInstance(hostType) as IPlatformHost;
        }
        catch (MissingMethodException ex)
        {
            loadFailure = ex;
            return null;
        }
        catch (MemberAccessException ex)
        {
            loadFailure = ex;
            return null;
        }
    }
}

/// <summary>
/// Fluent Avalonia <c>AppBuilder</c>-inspired desktop application configurator that eliminates window setup boilerplate
/// and automatically wires <see cref="MacConfig"/>, <see cref="MacUIContext"/>, <see cref="MacDispatcher"/>,
/// and the built-in <see cref="MacFeedbackHost"/> overlay layers (<see cref="MacMessage"/>, <see cref="MacNotification"/>,
/// <see cref="MacModal"/>, and <see cref="MacDrawerHost"/>).
/// </summary>
public sealed class MacAppBuilder
{
    private IPlatformHost? _host;
    private Func<IPlatformHost>? _hostFactory;

    private string _title = "MacUI.Sharp";
    private string? _subtitle;
    private int _width = 1120;
    private int _height = 740;
    private int _minWidth = 640;
    private int _minHeight = 420;
    private bool _borderlessChrome = true;
    private bool _resizable = true;
    private bool _topMost;
    private bool _showInTaskbar = true;
    private bool _startFullscreen;
    private float _windowOpacity = 1f;
    private bool _clickThrough;
    private MacPoint? _initialPosition;
    private bool _canMinimize = true;
    private bool _canMaximize = true;

    private MacTheme? _theme;
    private string? _language;
    private MacWindowMinimizeEffect? _minimizeEffect;
    private int? _minimizeDurationMs;
    private MacWindowMaximizeEffect? _maximizeEffect;
    private int? _maximizeDurationMs;
    private bool? _renderOnDemand;
    private MacPerformanceMode? _performanceMode;
    private MacFrameRateLimitMode? _frameRateMode;
    private int? _targetFps;
    private bool _forceSoftwareRenderer;
    private MacTextRenderingMode? _textRenderingMode;
    private bool _enableHighDpi = true;
    private MacImageSource? _icon;
    private MacWindowBackdropType? _backdrop;
    private bool? _followSystemTheme;
    private bool _preferWayland;
    private MacDevToolsOptions? _devToolsOptions;

    private Func<MacWindowRoot, MacSidebar>? _sidebarFactory;
    private MacElement? _staticContent;
    private Func<MacWindowRoot, MacElement>? _contentFactory;
    private readonly List<Action<MacWindowRoot, IPlatformWindow>> _windowConfigurators = new();
    private readonly List<Action<MacWindowClosingEventArgs>> _closingHandlers = new();
    private readonly List<HotkeyRegistrationSpec> _hotkeys = new();

    internal MacAppBuilder()
    {
    }

    /// <summary>
    /// Gets the explicitly configured custom <see cref="IPlatformHost"/> instance, if any.
    /// </summary>
    public IPlatformHost? PlatformHost => _host;

    /// <summary>
    /// Gets the configured in-app DevTools options when <see cref="UseDevTools(MacKey, Action{MacDevToolsOptions})"/>
    /// has been enabled on this builder, or <see langword="null"/> when DevTools are disabled.
    /// </summary>
    public MacDevToolsOptions? DevToolsOptions => _devToolsOptions;

    public MacAppBuilder UseHost(IPlatformHost host)
    {
        if (host == null)
            throw new ArgumentNullException(nameof(host));

        _host = host;
        _hostFactory = null;
        return this;
    }

    /// <summary>
    /// Configures a custom <see cref="IPlatformHost"/> instance (such as a headless test host)
    /// for this application builder. Equivalent to <see cref="UseHost(IPlatformHost)"/>.
    /// </summary>
    /// <param name="host">The custom platform host instance to use.</param>
    /// <returns>The same <see cref="MacAppBuilder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="host"/> is <see langword="null"/>.
    /// </exception>
    public MacAppBuilder UsePlatformHost(IPlatformHost host) => UseHost(host);

    public MacAppBuilder UseHostFactory(Func<IPlatformHost> factory)
    {
        if (factory == null)
            throw new ArgumentNullException(nameof(factory));

        _hostFactory = factory;
        _host = null;
        return this;
    }

    public MacAppBuilder UseTitle(string title, string? subtitle = null)
    {
        _title = title ?? string.Empty;
        _subtitle = subtitle;
        return this;
    }

    public MacAppBuilder UseSize(int width, int height, int? minWidth = null, int? minHeight = null)
    {
        int safeWidth = Math.Max(160, width);
        int safeHeight = Math.Max(120, height);
        int safeMinWidth = minWidth.HasValue
            ? MathHelper.Clamp(minWidth.Value, 120, safeWidth)
            : Math.Min(safeWidth, _minWidth);
        int safeMinHeight = minHeight.HasValue
            ? MathHelper.Clamp(minHeight.Value, 100, safeHeight)
            : Math.Min(safeHeight, _minHeight);

        _width = safeWidth;
        _height = safeHeight;
        _minWidth = safeMinWidth;
        _minHeight = safeMinHeight;
        return this;
    }

    public MacAppBuilder UseBorderlessChrome(bool enabled = true)
    {
        _borderlessChrome = enabled;
        return this;
    }

    public MacAppBuilder UseResizable(bool resizable = true)
    {
        _resizable = resizable;
        return this;
    }

    public MacAppBuilder UseTopMost(bool topMost = true)
    {
        _topMost = topMost;
        return this;
    }

    public MacAppBuilder UseShowInTaskbar(bool showInTaskbar = true)
    {
        _showInTaskbar = showInTaskbar;
        return this;
    }

    public MacAppBuilder UseFullscreen(bool fullscreen = true)
    {
        _startFullscreen = fullscreen;
        return this;
    }

    public MacAppBuilder UseWindowOpacity(float opacity)
    {
        _windowOpacity = float.IsNaN(opacity) || float.IsInfinity(opacity)
            ? 1f
            : MathHelper.Clamp(opacity, 0f, 1f);
        return this;
    }

    public MacAppBuilder UseClickThrough(bool clickThrough = true)
    {
        _clickThrough = clickThrough;
        return this;
    }

    public MacAppBuilder UsePosition(float x, float y)
    {
        _initialPosition = new MacPoint(x, y);
        return this;
    }

    public MacAppBuilder UsePosition(MacPoint position)
    {
        _initialPosition = position;
        return this;
    }

    public MacAppBuilder UseCanMinimize(bool canMinimize = true)
    {
        _canMinimize = canMinimize;
        return this;
    }

    public MacAppBuilder UseCanMaximize(bool canMaximize = true)
    {
        _canMaximize = canMaximize;
        return this;
    }

    public MacAppBuilder UseTheme(
        MacThemeMode mode,
        MacVisualStyle style = MacVisualStyle.LiquidGlass,
        MacAccentColor accent = MacAccentColor.Blue)
    {
        _theme = MacTheme.Create(mode, style, accent);
        return this;
    }

    public MacAppBuilder UseTheme(MacTheme theme)
    {
        if (theme == null)
            throw new ArgumentNullException(nameof(theme));

        _theme = theme;
        return this;
    }

    public MacAppBuilder UseLanguage(string languageCode)
    {
        _language = languageCode;
        return this;
    }

    public MacAppBuilder UseMinimizeEffect(MacWindowMinimizeEffect effect, int durationMs = 360)
    {
        _minimizeEffect = effect;
        _minimizeDurationMs = MathHelper.Clamp(durationMs, 80, 2000);
        return this;
    }

    public MacAppBuilder UseMaximizeEffect(MacWindowMaximizeEffect effect, int durationMs = 280)
    {
        _maximizeEffect = effect;
        _maximizeDurationMs = MathHelper.Clamp(durationMs, 80, 2000);
        return this;
    }

    public MacAppBuilder UseRenderOnDemand(bool enabled = true)
    {
        _renderOnDemand = enabled;
        return this;
    }

    /// <summary>
    /// Configures the global GPU/CPU performance profile (<see cref="MacPerformanceMode.HighQuality"/>,
    /// <see cref="MacPerformanceMode.Balanced"/>, or <see cref="MacPerformanceMode.PowerSaver"/>).
    /// </summary>
    public MacAppBuilder UsePerformanceMode(MacPerformanceMode mode)
    {
        _performanceMode = mode;
        return this;
    }

    /// <summary>
    /// Configures an explicit target animation frame rate (<c>&gt; 0</c> switches to
    /// <see cref="MacFrameRateLimitMode.FixedCap"/>; <c>&lt;= 0</c> switches to
    /// <see cref="MacFrameRateLimitMode.AutoVSync"/>).
    /// </summary>
    public MacAppBuilder UseTargetFps(int targetFps)
    {
        int normalized = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        _targetFps = normalized;
        _frameRateMode = normalized > 0
            ? MacFrameRateLimitMode.FixedCap
            : MacFrameRateLimitMode.AutoVSync;
        return this;
    }

    /// <summary>
    /// Configures the animation frame-rate limit mode and optional custom FPS cap (<c>0</c> = auto display refresh).
    /// </summary>
    public MacAppBuilder UseFrameRateMode(MacFrameRateLimitMode mode, int targetFps = 0)
    {
        _frameRateMode = mode;
        _targetFps = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        return this;
    }

    /// <summary>
    /// Unlocks active animation frame rate with VSync disabled (<see cref="MacFrameRateLimitMode.Unlimited"/>)
    /// when <paramref name="unlock"/> is <see langword="true"/>, or restores capped/auto VSync pacing when <see langword="false"/>.
    /// </summary>
    public MacAppBuilder UseUnlimitedFrameRate(bool unlock = true)
    {
        if (unlock)
        {
            _frameRateMode = MacFrameRateLimitMode.Unlimited;
        }
        else
        {
            int currentTarget = _targetFps ?? MacConfig.TargetFps;
            _frameRateMode = currentTarget > 0
                ? MacFrameRateLimitMode.FixedCap
                : MacFrameRateLimitMode.AutoVSync;
        }

        return this;
    }

    public MacAppBuilder UseSoftwareRenderer(bool forceSoftware = true)
    {
        _forceSoftwareRenderer = forceSoftware;
        return this;
    }

    public MacAppBuilder UseTextRendering(MacTextRenderingMode mode)
    {
        _textRenderingMode = mode;
        return this;
    }

    public MacAppBuilder UseHighDpi(bool enabled = true)
    {
        _enableHighDpi = enabled;
        return this;
    }

    public MacAppBuilder UseIcon(MacImageSource? icon)
    {
        _icon = icon;
        return this;
    }

    public MacAppBuilder UseBackdrop(MacWindowBackdropType backdrop)
    {
        _backdrop = backdrop;
        return this;
    }

    public MacAppBuilder FollowSystemTheme(bool enabled = true)
    {
        _followSystemTheme = enabled;
        return this;
    }

    public MacAppBuilder PreferWayland(bool enabled = true)
    {
        _preferWayland = enabled;
        return this;
    }

    /// <summary>
    /// Enables the built-in in-app DevTools inspector overlay on every window built by this
    /// <see cref="MacAppBuilder"/>, bound to <paramref name="toggleKey"/> and customized via the optional
    /// <paramref name="configure"/> callback.
    /// </summary>
    /// <param name="toggleKey">
    /// Keyboard key used to toggle the DevTools inspector overlay (defaults to <see cref="MacKey.F12"/>).
    /// </param>
    /// <param name="configure">
    /// Optional callback invoked to customize <see cref="MacDevToolsOptions"/> (such as modifier keys,
    /// dock position, panel width, performance HUD, layout bounds, dirty-rect heatmap, or telemetry capacities).
    /// </param>
    /// <returns>The same <see cref="MacAppBuilder"/> instance for fluent chaining.</returns>
    public MacAppBuilder UseDevTools(
        MacKey toggleKey = MacKey.F12,
        Action<MacDevToolsOptions>? configure = null)
    {
        var options = new MacDevToolsOptions
        {
            ToggleKey = toggleKey
        };

        configure?.Invoke(options);
        _devToolsOptions = options;
        return this;
    }

    public MacAppBuilder OnClosing(Action<MacWindowClosingEventArgs> handler)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));

        _closingHandlers.Add(handler);
        return this;
    }

    public MacAppBuilder UseHotkey(MacKey key, MacKeyModifiers modifiers, Action handler) =>
        UseHotkey(key, modifiers, handler, id: null);

    public MacAppBuilder UseHotkey(MacKey key, MacKeyModifiers modifiers, Action handler, string? id)
    {
        if (handler == null)
            throw new ArgumentNullException(nameof(handler));
        if (key == MacKey.Unknown)
            throw new ArgumentException("Hotkey must specify a valid MacKey.", nameof(key));

        _hotkeys.Add(new HotkeyRegistrationSpec(key, modifiers, handler, id));
        return this;
    }

    public MacAppBuilder UseSidebar(MacSidebar sidebar)
    {
        if (sidebar == null)
            throw new ArgumentNullException(nameof(sidebar));

        _sidebarFactory = _ => sidebar;
        return this;
    }

    public MacAppBuilder UseSidebar(Func<MacWindowRoot, MacSidebar> sidebarFactory)
    {
        if (sidebarFactory == null)
            throw new ArgumentNullException(nameof(sidebarFactory));

        _sidebarFactory = sidebarFactory;
        return this;
    }

    public MacAppBuilder UseContent(MacElement content)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        _staticContent = content;
        _contentFactory = null;
        return this;
    }

    public MacAppBuilder UseContent(Func<MacWindowRoot, MacElement> contentFactory)
    {
        if (contentFactory == null)
            throw new ArgumentNullException(nameof(contentFactory));

        _contentFactory = contentFactory;
        _staticContent = null;
        return this;
    }

    public MacAppBuilder ConfigureWindow(Action<MacWindowRoot, IPlatformWindow> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));

        _windowConfigurators.Add(configure);
        return this;
    }

    /// <summary>
    /// Builds and wires a complete <see cref="MacWindowRoot"/> with an auto-mounted <see cref="MacFeedbackHost"/>
    /// (enabling <see cref="MacMessage"/>, <see cref="MacNotification"/>, <see cref="MacModal"/>, and
    /// <see cref="MacDrawerHost"/> immediately) without opening a native OS window. Ideal for headless rendering and testing.
    /// Avoids clobbering an active native window's <see cref="MacUIContext"/> and automatically clears the headless
    /// context registration when the root or feedback host is detached.
    /// </summary>
    public MacWindowRoot BuildRoot() => BuildRoot(registerGlobalContext: MacUIContext.Window == null);

    /// <summary>
    /// Builds and wires a complete <see cref="MacWindowRoot"/> with an auto-mounted <see cref="MacFeedbackHost"/>
    /// without opening a native OS window, allowing callers to control whether this headless root registers into
    /// global <see cref="MacUIContext"/>.
    /// </summary>
    public MacWindowRoot BuildRoot(bool registerGlobalContext)
    {
        MacWindowRoot root = BuildRootInternal(
            platformWindow: null,
            host: null,
            applyGlobals: true,
            registerUiContext: registerGlobalContext,
            useScopedUiContext: false,
            configBinding: out IDisposable configBinding,
            uiContextBinding: out _,
            feedbackHost: out MacFeedbackHost feedbackHost);

        AttachHeadlessCleanup(root, feedbackHost, configBinding, registerGlobalContext);
        return root;
    }

    /// <summary>
    /// Builds and wires a complete <see cref="MacWindowRoot"/> with an auto-mounted <see cref="MacFeedbackHost"/>
    /// without opening a native OS window and returns a deterministic <paramref name="binding"/> that detaches
    /// <see cref="MacConfig"/> and restores or clears <see cref="MacUIContext"/> when disposed.
    /// </summary>
    public MacWindowRoot BuildRoot(out IDisposable binding)
    {
        MacWindowRoot root = BuildRootInternal(
            platformWindow: null,
            host: null,
            applyGlobals: true,
            registerUiContext: true,
            useScopedUiContext: true,
            configBinding: out IDisposable configBinding,
            uiContextBinding: out IDisposable? uiContextBinding,
            feedbackHost: out _);

        binding = new CompositeDisposable(uiContextBinding, configBinding);
        return root;
    }

    /// <summary>
    /// Creates the native desktop window, attaches the visual tree and global facades, runs the native event loop,
    /// and cleans up bindings and platform resources when the window closes.
    /// </summary>
    public void Run()
    {
        bool ownsHost;
        IPlatformHost host;
        if (_host != null)
        {
            host = _host;
            ownsHost = false;
        }
        else if (_hostFactory != null)
        {
            host = _hostFactory();
            ownsHost = true;
        }
        else
        {
            host = MacApp.CreateDefaultPlatformHost();
            ownsHost = true;
        }

        IPlatformWindow? window = null;
        MacWindowRoot? root = null;
        MacManagedWindow? mainManaged = null;
        IDisposable? configBinding = null;
        IDisposable? uiContextBinding = null;

        try
        {
            ApplyConfiguredGlobals();

            var windowOptions = new MacWindowOptions
            {
                Title = _title,
                Width = _width,
                Height = _height,
                MinWidth = _minWidth,
                MinHeight = _minHeight,
                BorderlessCustomChrome = _borderlessChrome,
                Resizable = _resizable,
                StartCentered = !_initialPosition.HasValue,
                TitleBarHeight = (int)MacTitleBar.DefaultHeight,
                Icon = _icon,
                Backdrop = _backdrop ?? MacConfig.Backdrop,
                TopMost = _topMost,
                ShowInTaskbar = _showInTaskbar,
                CanMinimize = _canMinimize,
                CanMaximize = _canMaximize,
                WindowOpacity = _windowOpacity,
                ClickThrough = _clickThrough,
                StartFullscreen = _startFullscreen,
                InitialPosition = _initialPosition,
                TransitionOptions = new MacWindowTransitionOptions
                {
                    MinimizeEffect = MacConfig.MinimizeEffect,
                    DurationMs = MacConfig.MinimizeDurationMs,
                    MaximizeEffect = MacConfig.MaximizeEffect,
                    MaximizeDurationMs = MacConfig.MaximizeDurationMs
                }
            };

            var platformOptions = new MacPlatformOptions
            {
                RenderOnDemand = MacConfig.RenderOnDemand,
                TargetFps = MacConfig.TargetFps,
                FrameRateMode = MacConfig.FrameRateMode,
                PerformanceMode = MacConfig.PerformanceMode,
                PreferredBackends = _forceSoftwareRenderer
                    ? new[] { RenderBackendType.Software }
                    : Array.Empty<RenderBackendType>(),
                EnableDriverBlacklist = true,
                EnablePerMonitorDpi = _enableHighDpi,
                PreferWayland = _preferWayland
            };

            window = host.CreateWindow(windowOptions, platformOptions);
            MacDispatcher.Bind(host);
            MacWindowManager.BindHost(host);
            MacWindowManager.SetDefaultPlatformOptions(platformOptions);

            root = BuildRootInternal(
                window,
                host,
                applyGlobals: false,
                registerUiContext: true,
                useScopedUiContext: true,
                configBinding: out configBinding,
                uiContextBinding: out uiContextBinding,
                feedbackHost: out MacFeedbackHost feedbackHost);

            mainManaged = MacWindowManager.RegisterExistingWindow(
                root,
                window,
                feedbackHost: feedbackHost,
                binding: null,
                isModal: false,
                owner: null,
                ownsWindow: false);

            for (int i = 0; i < _windowConfigurators.Count; i++)
                _windowConfigurators[i](root, window);

            host.Run(window);
        }
        finally
        {
            MacWindowManager.CloseAll();
            mainManaged?.Dispose();
            MacWindowManager.UnbindHost();
            root?.DetachPlatformWindow();
            MacDispatcher.CancelAll();
            MacDispatcher.Unbind();
            uiContextBinding?.Dispose();
            configBinding?.Dispose();
            window?.Dispose();
            if (ownsHost)
                host.Dispose();
        }
    }

    private void ApplyConfiguredGlobals()
    {
        if (_theme != null)
            MacConfig.SetTheme(_theme);

        if (_language != null)
            MacConfig.Language = _language;

        if (_minimizeEffect.HasValue)
            MacConfig.SetMinimizeEffect(_minimizeEffect.Value, _minimizeDurationMs);
        else if (_minimizeDurationMs.HasValue)
            MacConfig.SetMinimizeEffect(MacConfig.MinimizeEffect, _minimizeDurationMs.Value);

        if (_maximizeEffect.HasValue)
            MacConfig.SetMaximizeEffect(_maximizeEffect.Value, _maximizeDurationMs);
        else if (_maximizeDurationMs.HasValue)
            MacConfig.SetMaximizeEffect(MacConfig.MaximizeEffect, _maximizeDurationMs.Value);

        if (_renderOnDemand.HasValue)
            MacConfig.RenderOnDemand = _renderOnDemand.Value;

        if (_textRenderingMode.HasValue)
            MacConfig.SetTextRenderingMode(_textRenderingMode.Value);

        if (_followSystemTheme.HasValue)
            MacConfig.FollowSystemTheme = _followSystemTheme.Value;

        if (_backdrop.HasValue)
            MacConfig.SetBackdrop(_backdrop.Value);

        if (_performanceMode.HasValue)
            MacConfig.SetPerformanceMode(_performanceMode.Value);

        if (_frameRateMode.HasValue)
            MacConfig.SetFrameRateLimit(_frameRateMode.Value, _targetFps ?? MacConfig.TargetFps);
        else if (_targetFps.HasValue)
            MacConfig.TargetFps = _targetFps.Value;
    }

    private MacWindowRoot BuildRootInternal(
        IPlatformWindow? platformWindow,
        IPlatformHost? host,
        bool applyGlobals,
        bool registerUiContext,
        bool useScopedUiContext,
        out IDisposable configBinding,
        out IDisposable? uiContextBinding,
        out MacFeedbackHost feedbackHost)
    {
        if (applyGlobals)
            ApplyConfiguredGlobals();

        var root = new MacWindowRoot(MacConfig.Theme);
        root.TitleBar.Title = _title;
        root.TitleBar.Subtitle = _subtitle;

        if (_topMost)
            root.TopMost = true;
        if (!_showInTaskbar)
            root.ShowInTaskbar = false;
        if (_windowOpacity < 0.999f)
            root.WindowOpacity = _windowOpacity;
        if (_clickThrough)
            root.ClickThrough = true;
        if (!_canMinimize)
            root.CanMinimize = false;
        if (!_canMaximize)
            root.CanMaximize = false;

        if (_icon != null)
            root.SetWindowIcon(_icon);

        MacWindowBackdropType effectiveBackdrop = _backdrop ?? MacConfig.Backdrop;
        if (effectiveBackdrop != MacWindowBackdropType.None)
            root.SetBackdrop(effectiveBackdrop);

        for (int i = 0; i < _closingHandlers.Count; i++)
            root.Closing += _closingHandlers[i];

        for (int i = 0; i < _hotkeys.Count; i++)
        {
            HotkeyRegistrationSpec hk = _hotkeys[i];
            root.Hotkeys.Register(hk.Key, hk.Modifiers, hk.Handler, hk.Id);
        }

        feedbackHost = new MacFeedbackHost();
        root.FeedbackOverlay = feedbackHost;

        IDisposable? localConfigBinding = null;
        IDisposable? localUiContextBinding = null;
        bool registeredUnscopedContext = false;

        try
        {
            // Attach platform window BEFORE invoking user sidebar/content factories so initial
            // construction immediately sees AttachedWindow, MacScreen.FromWindow, and ActiveBackendLabel.
            if (platformWindow != null)
                root.AttachPlatformWindow(platformWindow);

            localConfigBinding = MacConfig.AttachWindow(root, platformWindow);
            if (registerUiContext)
            {
                if (useScopedUiContext)
                {
                    localUiContextBinding = MacUIContext.Register(
                        root,
                        toastManager: feedbackHost.ToastManager,
                        notificationCenter: feedbackHost.NotificationCenter,
                        drawer: feedbackHost.Drawer,
                        window: platformWindow,
                        host: host);
                }
                else
                {
                    MacUIContext.SwitchActive(
                        root,
                        toastManager: feedbackHost.ToastManager,
                        notificationCenter: feedbackHost.NotificationCenter,
                        drawer: feedbackHost.Drawer,
                        window: platformWindow,
                        host: host);
                    registeredUnscopedContext = true;
                }
            }

            if (_sidebarFactory != null)
                root.Sidebar = _sidebarFactory(root);

            MacElement? userContent = _contentFactory != null
                ? _contentFactory(root)
                : _staticContent;

            root.Content = userContent;

            if (_devToolsOptions != null)
            {
                MacDevToolsOptions source = _devToolsOptions;
                root.EnableDevTools(source.ToggleKey, target => CopyDevToolsOptions(source, target));
            }
        }
        catch
        {
            if (platformWindow != null)
                root.DetachPlatformWindow();

            if (localUiContextBinding != null)
                localUiContextBinding.Dispose();
            else if (registeredUnscopedContext)
                MacUIContext.ClearIfRoot(root);

            localConfigBinding?.Dispose();
            throw;
        }

        configBinding = localConfigBinding;
        uiContextBinding = localUiContextBinding;
        return root;
    }

    private static void CopyDevToolsOptions(MacDevToolsOptions source, MacDevToolsOptions target)
    {
        target.ToggleKey = source.ToggleKey;
        target.ToggleModifiers = source.ToggleModifiers;
        target.ShowPerformanceHud = source.ShowPerformanceHud;
        target.ShowLayoutBounds = source.ShowLayoutBounds;
        target.ShowDirtyRectHeatmap = source.ShowDirtyRectHeatmap;
        target.DockPosition = source.DockPosition;
        target.PanelWidth = source.PanelWidth;
        target.MaxEventLogEntries = source.MaxEventLogEntries;
        target.MaxFrameSamples = source.MaxFrameSamples;
    }

    private static void AttachHeadlessCleanup(
        MacWindowRoot root,
        MacFeedbackHost feedbackHost,
        IDisposable configBinding,
        bool registeredUiContext)
    {
        var weakRoot = new WeakReference<MacWindowRoot>(root);
        int cleanedUp = 0;
        Action? cleanup = null;

        cleanup = () =>
        {
            if (Interlocked.Exchange(ref cleanedUp, 1) != 0)
                return;

            feedbackHost.DetachedFromVisualTree -= cleanup;
            if (weakRoot.TryGetTarget(out MacWindowRoot? liveRoot))
            {
                liveRoot.DetachedFromVisualTree -= cleanup;
                if (registeredUiContext)
                    MacUIContext.ClearIfRoot(liveRoot);
            }

            configBinding.Dispose();
        };

        feedbackHost.DetachedFromVisualTree += cleanup;
        root.DetachedFromVisualTree += cleanup;
    }

    private sealed class CompositeDisposable : IDisposable
    {
        private IDisposable? _first;
        private IDisposable? _second;

        public CompositeDisposable(IDisposable? first, IDisposable? second)
        {
            _first = first;
            _second = second;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _first, null)?.Dispose();
            Interlocked.Exchange(ref _second, null)?.Dispose();
        }
    }

    private readonly struct HotkeyRegistrationSpec
    {
        public HotkeyRegistrationSpec(MacKey key, MacKeyModifiers modifiers, Action handler, string? id)
        {
            Key = key;
            Modifiers = modifiers;
            Handler = handler;
            Id = id;
        }

        public MacKey Key { get; }
        public MacKeyModifiers Modifiers { get; }
        public Action Handler { get; }
        public string? Id { get; }
    }
}
