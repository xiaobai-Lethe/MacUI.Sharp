using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Facades;

/// <summary>
/// Represents a live desktop window tracked by <see cref="MacWindowManager"/>, pairing its
/// <see cref="MacWindowRoot"/> visual tree, native <see cref="IPlatformWindow"/>, embedded
/// <see cref="MacFeedbackHost"/>, modal/owner metadata, and deterministic disposable bindings.
/// </summary>
public sealed class MacManagedWindow : IDisposable
{
    private readonly object _sync = new();
    private readonly List<IDisposable> _bindings = new();
    private readonly bool _ownsWindow;
    private Action? _detachEvents;
    private Action<MacManagedWindow>? _onDisposed;
    private int _closingFlag;
    private int _closedFlag;
    private int _disposedFlag;

    internal MacManagedWindow(
        MacWindowRoot root,
        IPlatformWindow window,
        MacFeedbackHost? feedbackHost,
        IEnumerable<IDisposable>? bindings,
        bool isModal,
        MacWindowRoot? owner,
        bool ownsWindow,
        Action<MacManagedWindow>? onDisposed)
    {
        Root = root ?? throw new ArgumentNullException(nameof(root));
        Window = window ?? throw new ArgumentNullException(nameof(window));
        FeedbackHost = feedbackHost;
        IsModal = isModal;
        Owner = owner;
        _ownsWindow = ownsWindow;
        _onDisposed = onDisposed;

        if (bindings != null)
        {
            foreach (IDisposable binding in bindings)
            {
                if (binding != null)
                    _bindings.Add(binding);
            }
        }
    }

    /// <summary>
    /// Gets the visual tree root hosted by this managed window.
    /// </summary>
    public MacWindowRoot Root { get; }

    /// <summary>
    /// Gets the underlying native platform window instance.
    /// </summary>
    public IPlatformWindow Window { get; }

    /// <summary>
    /// Gets the embedded <see cref="MacFeedbackHost"/> mounted on <see cref="Root"/>, if present.
    /// </summary>
    public MacFeedbackHost? FeedbackHost { get; }

    /// <summary>
    /// Gets a value indicating whether this window was opened as a modal dialog.
    /// </summary>
    public bool IsModal { get; }

    /// <summary>
    /// Gets the logical owner <see cref="MacWindowRoot"/> associated with this window, if any.
    /// </summary>
    public MacWindowRoot? Owner { get; }

    /// <summary>
    /// Gets a value indicating whether this managed window has already closed or been disposed.
    /// </summary>
    public bool IsClosed => Volatile.Read(ref _closedFlag) != 0;

    /// <summary>
    /// Gets a value indicating whether this window is currently open and active in the host OS.
    /// </summary>
    public bool IsActive => !IsClosed && Window.IsActive;

    /// <summary>
    /// Attaches an additional <see cref="IDisposable"/> resource or subscription to be disposed
    /// automatically when this managed window closes.
    /// </summary>
    /// <param name="binding">The disposable resource or subscription to bind to this window's lifetime.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="binding"/> is <see langword="null"/>.</exception>
    public void AddBinding(IDisposable binding)
    {
        if (binding == null)
            throw new ArgumentNullException(nameof(binding));

        bool alreadyDisposed;
        lock (_sync)
        {
            alreadyDisposed = Volatile.Read(ref _disposedFlag) != 0;
            if (!alreadyDisposed)
                _bindings.Add(binding);
        }

        if (alreadyDisposed)
            binding.Dispose();
    }

    /// <summary>
    /// Requests the underlying native window to close.
    /// </summary>
    public void Close()
    {
        if (IsClosed)
            return;

        if (Interlocked.Exchange(ref _closingFlag, 1) != 0)
            return;

        try
        {
            if (!IsClosed)
                Window.Close();
        }
        finally
        {
            Volatile.Write(ref _closingFlag, 0);
        }
    }

    internal void SetEventDetacher(Action detachEvents)
    {
        if (Volatile.Read(ref _disposedFlag) != 0)
        {
            try
            {
                detachEvents();
            }
            catch
            {
                // Best-effort event detachment during shutdown
            }
            return;
        }

        Action? previous = Interlocked.Exchange(ref _detachEvents, detachEvents);
        if (previous != null)
        {
            try
            {
                previous();
            }
            catch
            {
                // Best-effort previous detacher cleanup
            }
        }

        if (Volatile.Read(ref _disposedFlag) != 0)
        {
            Action? stale = Interlocked.Exchange(ref _detachEvents, null);
            if (stale != null)
            {
                try
                {
                    stale();
                }
                catch
                {
                    // Best-effort event detachment during shutdown
                }
            }
        }
    }

    internal bool MarkClosedAndCleanup()
    {
        bool firstClose = Interlocked.Exchange(ref _closedFlag, 1) == 0;
        DisposeInternal(notifyManager: false);
        return firstClose;
    }

    /// <summary>
    /// Releases all attached bindings, detaches window event handlers, disposes owned native window resources,
    /// and notifies <see cref="MacWindowManager"/> to unregister this window.
    /// </summary>
    public void Dispose()
    {
        DisposeInternal(notifyManager: true);
    }

    private void DisposeInternal(bool notifyManager)
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            return;

        Interlocked.Exchange(ref _closedFlag, 1);

        Action? detach = Interlocked.Exchange(ref _detachEvents, null);
        if (detach != null)
        {
            try
            {
                detach();
            }
            catch
            {
                // Best-effort event detachment during shutdown
            }
        }

        IDisposable[] snapshot;
        lock (_sync)
        {
            snapshot = _bindings.ToArray();
            _bindings.Clear();
        }

        for (int i = snapshot.Length - 1; i >= 0; i--)
        {
            try
            {
                snapshot[i].Dispose();
            }
            catch
            {
                // Best-effort cleanup during window shutdown
            }
        }

        if (_ownsWindow)
        {
            try
            {
                Root.DetachPlatformWindow();
            }
            catch
            {
                // Best-effort handler detachment during shutdown
            }

            try
            {
                Window.Dispose();
            }
            catch
            {
                // Best-effort native window disposal
            }
        }

        Action<MacManagedWindow>? onDisposed = Interlocked.Exchange(ref _onDisposed, null);
        if (notifyManager)
            onDisposed?.Invoke(this);
    }
}

/// <summary>
/// Specifies when closing desktop windows triggers application shutdown and
/// <see cref="MacWindowManager.ShutdownRequested"/>.
/// </summary>
public enum MacShutdownMode
{
    /// <summary>
    /// Requests application shutdown when the last open desktop window closes (default).
    /// </summary>
    OnLastWindowClose = 0,

    /// <summary>
    /// Requests application shutdown when <see cref="MacWindowManager.MainWindow"/> closes.
    /// </summary>
    OnMainWindowClose = 1,

    /// <summary>
    /// Never automatically shuts down on window close; shutdown occurs only when requested explicitly.
    /// </summary>
    OnExplicitShutdown = 2
}

/// <summary>
/// Centralized multi-window coordinator managing secondary tool windows, modal dialogs,
/// lifecycle cleanup, shutdown policies, and automatic <see cref="MacUIContext"/> switching when windows gain focus.
/// </summary>
public static class MacWindowManager
{
    private static readonly object Sync = new();
    private static readonly List<MacManagedWindow> ManagedWindows = new();
    private static readonly MacWindowTransitionOptions DefaultTransitionOptions = new();
    private static IPlatformHost? _host;
    private static MacManagedWindow? _activeWindow;
    private static MacPlatformOptions? _defaultPlatformOptions;
    private static MacShutdownMode _shutdownMode = MacShutdownMode.OnLastWindowClose;
    private static IPlatformWindow? _mainWindow;

    /// <summary>
    /// Raised whenever a managed window is registered or opened.
    /// </summary>
    public static event Action<MacManagedWindow>? WindowOpened;

    /// <summary>
    /// Raised whenever a managed window closes or is disposed.
    /// </summary>
    public static event Action<MacManagedWindow>? WindowClosed;

    /// <summary>
    /// Raised when a window close satisfies <see cref="ShutdownMode"/> or when
    /// <see cref="RequestShutdown"/> is invoked explicitly.
    /// </summary>
    public static event Action? ShutdownRequested;

    /// <summary>
    /// Gets or sets the application shutdown policy evaluated when windows close
    /// (defaults to <see cref="MacShutdownMode.OnLastWindowClose"/>).
    /// </summary>
    public static MacShutdownMode ShutdownMode
    {
        get
        {
            lock (Sync)
                return _shutdownMode;
        }
        set
        {
            lock (Sync)
                _shutdownMode = value;
        }
    }

    /// <summary>
    /// Gets or sets the designated main <see cref="IPlatformWindow"/> monitored when
    /// <see cref="ShutdownMode"/> is <see cref="MacShutdownMode.OnMainWindowClose"/>.
    /// </summary>
    public static IPlatformWindow? MainWindow
    {
        get
        {
            lock (Sync)
                return _mainWindow;
        }
        set
        {
            lock (Sync)
                _mainWindow = value;
        }
    }

    /// <summary>
    /// Gets the currently bound <see cref="IPlatformHost"/> used to spawn new native windows, if any.
    /// </summary>
    public static IPlatformHost? Host
    {
        get
        {
            lock (Sync)
                return _host;
        }
    }

    /// <summary>
    /// Gets a snapshot of all currently open managed windows.
    /// </summary>
    public static IReadOnlyList<MacManagedWindow> Windows
    {
        get
        {
            lock (Sync)
                return ManagedWindows.ToArray();
        }
    }

    /// <summary>
    /// Gets the most recently activated live managed window, or <see langword="null"/> when none are open.
    /// </summary>
    public static MacManagedWindow? ActiveWindow
    {
        get
        {
            lock (Sync)
                return _activeWindow;
        }
    }

    /// <summary>
    /// Binds the active <see cref="IPlatformHost"/> used by <see cref="Open"/> and <see cref="OpenDialog(MacWindowOptions, Func{MacWindowRoot, MacElement}, MacWindowRoot, Action{MacWindowRoot, IPlatformWindow})"/>.
    /// </summary>
    /// <param name="host">The platform host responsible for creating and managing native windows.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="host"/> is <see langword="null"/>.</exception>
    public static void BindHost(IPlatformHost host)
    {
        if (host == null)
            throw new ArgumentNullException(nameof(host));

        lock (Sync)
            _host = host;
    }

    /// <summary>
    /// Unbinds the current <see cref="IPlatformHost"/> (typically called on application exit or in tests).
    /// </summary>
    public static void UnbindHost()
    {
        lock (Sync)
        {
            _host = null;
            _defaultPlatformOptions = null;
            _mainWindow = null;
        }
    }

    /// <summary>
    /// Evaluates whether closing <paramref name="closedWindow"/> with
    /// <paramref name="remainingOpenWindowCount"/> remaining open windows should trigger
    /// application shutdown under the current <see cref="ShutdownMode"/>.
    /// </summary>
    /// <param name="closedWindow">The platform window that was just closed.</param>
    /// <param name="remainingOpenWindowCount">Number of other managed windows that remain open.</param>
    /// <returns><see langword="true"/> if application shutdown should be triggered; otherwise <see langword="false"/>.</returns>
    public static bool ShouldShutdownOnWindowClosed(IPlatformWindow closedWindow, int remainingOpenWindowCount)
    {
        MacShutdownMode mode;
        IPlatformWindow? mainWindow;
        lock (Sync)
        {
            mode = _shutdownMode;
            mainWindow = _mainWindow;
        }

        return EvaluateShutdown(mode, mainWindow, closedWindow, remainingOpenWindowCount);
    }

    /// <summary>
    /// Explicitly raises <see cref="ShutdownRequested"/> and asks the currently bound
    /// <see cref="IPlatformHost"/> (if any) to exit its event loop.
    /// </summary>
    public static void RequestShutdown()
    {
        IPlatformHost? currentHost;
        lock (Sync)
            currentHost = _host ?? MacUIContext.Host;

        ShutdownRequested?.Invoke();
        currentHost?.RequestExit();
    }

    /// <summary>
    /// Configures the default <see cref="MacPlatformOptions"/> template (preferred rendering backends,
    /// Vulkan, driver blacklist, HiDPI, and Wayland preference) inherited by windows created via
    /// <see cref="Open"/> and <see cref="OpenDialog(MacWindowOptions, Func{MacWindowRoot, MacElement}, MacWindowRoot, Action{MacWindowRoot, IPlatformWindow})"/>.
    /// Automatically populated by <see cref="MacAppBuilder.Run"/>.
    /// </summary>
    /// <param name="options">Template options to clone and store, or <see langword="null"/> to clear stored defaults.</param>
    public static void SetDefaultPlatformOptions(MacPlatformOptions? options)
    {
        lock (Sync)
        {
            _defaultPlatformOptions = options != null ? ClonePlatformOptions(options) : null;
        }
    }

    /// <summary>
    /// Returns a cloned snapshot of the currently configured default <see cref="MacPlatformOptions"/>, if any.
    /// </summary>
    /// <returns>A cloned <see cref="MacPlatformOptions"/> instance, or <see langword="null"/> when no defaults are configured.</returns>
    public static MacPlatformOptions? GetDefaultPlatformOptions()
    {
        lock (Sync)
        {
            return _defaultPlatformOptions != null ? ClonePlatformOptions(_defaultPlatformOptions) : null;
        }
    }

    /// <summary>
    /// Registers an already-created <see cref="MacWindowRoot"/> and <see cref="IPlatformWindow"/>
    /// with <see cref="MacWindowManager"/> so activation changes automatically switch <see cref="MacUIContext"/>.
    /// </summary>
    /// <param name="root">The visual tree root hosted by <paramref name="window"/>.</param>
    /// <param name="window">The native platform window to track.</param>
    /// <param name="feedbackHost">Optional embedded <see cref="MacFeedbackHost"/> associated with <paramref name="root"/>.</param>
    /// <param name="binding">Optional initial <see cref="IDisposable"/> resource to dispose when the window closes.</param>
    /// <param name="isModal"><see langword="true"/> if this window represents a modal dialog; otherwise <see langword="false"/>.</param>
    /// <param name="owner">Optional logical owner <see cref="MacWindowRoot"/>.</param>
    /// <param name="ownsWindow"><see langword="true"/> to transfer native window disposal ownership to the returned <see cref="MacManagedWindow"/>.</param>
    /// <returns>The tracked <see cref="MacManagedWindow"/> handle.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> or <paramref name="window"/> is <see langword="null"/>.</exception>
    public static MacManagedWindow RegisterExistingWindow(
        MacWindowRoot root,
        IPlatformWindow window,
        MacFeedbackHost? feedbackHost = null,
        IDisposable? binding = null,
        bool isModal = false,
        MacWindowRoot? owner = null,
        bool ownsWindow = false)
    {
        return RegisterExistingWindowInternal(
            root,
            window,
            feedbackHost,
            binding,
            isModal,
            owner,
            ownsWindow,
            explicitHost: null);
    }

    private static MacManagedWindow RegisterExistingWindowInternal(
        MacWindowRoot root,
        IPlatformWindow window,
        MacFeedbackHost? feedbackHost,
        IDisposable? binding,
        bool isModal,
        MacWindowRoot? owner,
        bool ownsWindow,
        IPlatformHost? explicitHost)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (window == null)
            throw new ArgumentNullException(nameof(window));

        IDisposable[]? bindings = binding != null ? new[] { binding } : null;
        var managed = new MacManagedWindow(
            root,
            window,
            feedbackHost,
            bindings,
            isModal,
            owner,
            ownsWindow,
            onDisposed: HandleManagedWindowClosed);

        Action<bool> onActivationChanged = isActive =>
        {
            if (isActive)
                HandleWindowActivated(managed);
        };

        Action onClosed = () => HandleManagedWindowClosed(managed);

        bool shouldSwitchContext;
        IPlatformHost? currentHost;
        lock (Sync)
        {
            ManagedWindows.Add(managed);
            shouldSwitchContext = _activeWindow == null || _activeWindow.IsClosed || window.IsActive;
            if (shouldSwitchContext)
                _activeWindow = managed;
            currentHost = explicitHost ?? _host ?? MacUIContext.Host;
        }

        try
        {
            managed.SetEventDetacher(() =>
            {
                window.ActivationChanged -= onActivationChanged;
                window.Closed -= onClosed;
            });

            window.ActivationChanged += onActivationChanged;
            window.Closed += onClosed;
        }
        catch
        {
            UnregisterWindow(managed, raiseClosedEvent: false, evaluateShutdown: false);
            throw;
        }

        if (shouldSwitchContext && !managed.IsClosed)
        {
            SwitchUiContext(managed, currentHost);
            if (managed.IsClosed)
                SyncUiContextAfterClose(managed, switchedActive: true);
        }

        try
        {
            WindowOpened?.Invoke(managed);
        }
        catch
        {
            UnregisterWindow(managed, raiseClosedEvent: false, evaluateShutdown: false);
            throw;
        }

        return managed;
    }

    /// <summary>
    /// Opens a new managed secondary window hosted by the currently bound <see cref="IPlatformHost"/>,
    /// wires <see cref="MacConfig"/>, <see cref="MacFeedbackHost"/>, and <see cref="MacUIContext"/> activation tracking,
    /// and shows the native window immediately.
    /// </summary>
    /// <param name="options">Window creation options (title, dimensions, chrome, backdrop, and transition settings).</param>
    /// <param name="contentFactory">Factory invoked with the created <see cref="MacWindowRoot"/> to construct the window content.</param>
    /// <param name="owner">Optional logical owner <see cref="MacWindowRoot"/> whose native handle is propagated when <see cref="MacWindowOptions.OwnerHandle"/> is unset.</param>
    /// <param name="modal"><see langword="true"/> to present the window modally; otherwise <see langword="false"/>.</param>
    /// <param name="configure">Optional post-registration callback allowing additional customization before the window is shown.</param>
    /// <returns>The live <see cref="MacManagedWindow"/> handle tracking the newly opened window.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="contentFactory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when no <see cref="IPlatformHost"/> is bound via <see cref="BindHost(IPlatformHost)"/> or <see cref="MacUIContext"/>.</exception>
    public static MacManagedWindow Open(
        MacWindowOptions options,
        Func<MacWindowRoot, MacElement> contentFactory,
        MacWindowRoot? owner = null,
        bool modal = false,
        Action<MacWindowRoot, IPlatformWindow>? configure = null)
    {
        return OpenCore(explicitHost: null, options, contentFactory, owner, modal, configure);
    }

    private static MacManagedWindow OpenCore(
        IPlatformHost? explicitHost,
        MacWindowOptions options,
        Func<MacWindowRoot, MacElement> contentFactory,
        MacWindowRoot? owner,
        bool modal,
        Action<MacWindowRoot, IPlatformWindow>? configure)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));
        if (contentFactory == null)
            throw new ArgumentNullException(nameof(contentFactory));

        IPlatformHost? host = explicitHost ?? Host ?? MacUIContext.Host;
        if (host == null)
        {
            throw new InvalidOperationException(
                "MacWindowManager is not bound to an IPlatformHost. Call MacWindowManager.BindHost(host) or launch via MacApp.Create().Run().");
        }

        bool hasExplicitBackdrop = options.Backdrop != MacWindowBackdropType.None;
        bool hasCustomTransitions = HasCustomTransitionOptions(options.TransitionOptions);
        MacWindowTransitionOptions effectiveTransitions = hasCustomTransitions
            ? new MacWindowTransitionOptions
            {
                MinimizeEffect = options.TransitionOptions!.MinimizeEffect,
                DurationMs = options.TransitionOptions.DurationMs,
                MaximizeEffect = options.TransitionOptions.MaximizeEffect,
                MaximizeDurationMs = options.TransitionOptions.MaximizeDurationMs,
                MeshColumns = options.TransitionOptions.MeshColumns,
                MeshRows = options.TransitionOptions.MeshRows
            }
            : new MacWindowTransitionOptions
            {
                MinimizeEffect = MacConfig.MinimizeEffect,
                DurationMs = MacConfig.MinimizeDurationMs,
                MaximizeEffect = MacConfig.MaximizeEffect,
                MaximizeDurationMs = MacConfig.MaximizeDurationMs,
                MeshColumns = options.TransitionOptions?.MeshColumns ?? DefaultTransitionOptions.MeshColumns,
                MeshRows = options.TransitionOptions?.MeshRows ?? DefaultTransitionOptions.MeshRows
            };

        MacWindowOptions effectiveOptions = new()
        {
            Title = options.Title,
            Width = options.Width,
            Height = options.Height,
            MinWidth = options.MinWidth,
            MinHeight = options.MinHeight,
            MaxWidth = Math.Max(0, options.MaxWidth),
            MaxHeight = Math.Max(0, options.MaxHeight),
            BorderlessCustomChrome = options.BorderlessCustomChrome,
            Resizable = options.Resizable,
            StartCentered = options.StartCentered,
            TitleBarHeight = options.TitleBarHeight,
            TransitionOptions = effectiveTransitions,
            Icon = options.Icon,
            Backdrop = hasExplicitBackdrop ? options.Backdrop : MacConfig.Backdrop,
            OwnerHandle = options.OwnerHandle,
            IsModal = modal || options.IsModal,
            TopMost = options.TopMost,
            ShowInTaskbar = options.ShowInTaskbar,
            CanMinimize = options.CanMinimize,
            CanMaximize = options.CanMaximize,
            WindowOpacity = options.WindowOpacity,
            ClickThrough = options.ClickThrough,
            StartFullscreen = options.StartFullscreen,
            InitialPosition = options.InitialPosition
        };

        if (owner != null && effectiveOptions.OwnerHandle == IntPtr.Zero)
        {
            IPlatformWindow? ownerWindow = ResolveOwnerWindow(owner);
            if (ownerWindow != null && ownerWindow.NativeHandle != IntPtr.Zero)
            {
                effectiveOptions.OwnerHandle = ownerWindow.NativeHandle;
            }
        }

        MacPlatformOptions? defaults = GetDefaultPlatformOptions();
        var platformOptions = new MacPlatformOptions
        {
            PreferredBackends = defaults != null
                ? defaults.PreferredBackends
                : Array.Empty<RenderBackendType>(),
            EnableVulkan = defaults?.EnableVulkan ?? false,
            EnableDriverBlacklist = defaults?.EnableDriverBlacklist ?? true,
            AdditionalBlacklistedRenderers = defaults != null
                ? defaults.AdditionalBlacklistedRenderers
                : Array.Empty<string>(),
            PerformanceMode = MacConfig.PerformanceMode,
            FrameRateMode = MacConfig.FrameRateMode,
            TargetFps = MacConfig.TargetFps,
            RenderOnDemand = MacConfig.RenderOnDemand,
            EnablePerMonitorDpi = defaults?.EnablePerMonitorDpi ?? true,
            PreferWayland = defaults?.PreferWayland ?? false
        };

        IPlatformWindow window = host.CreateWindow(effectiveOptions, platformOptions);
        var root = new MacWindowRoot(MacConfig.Theme);
        IDisposable? configBinding = null;
        MacManagedWindow? managed = null;

        try
        {
            root.TitleBar.Title = effectiveOptions.Title ?? string.Empty;

            if (effectiveOptions.TopMost)
                root.TopMost = true;
            if (!effectiveOptions.ShowInTaskbar)
                root.ShowInTaskbar = false;
            if (effectiveOptions.WindowOpacity < 0.999f)
                root.WindowOpacity = effectiveOptions.WindowOpacity;
            if (effectiveOptions.ClickThrough)
                root.ClickThrough = true;
            if (!effectiveOptions.CanMinimize)
                root.CanMinimize = false;
            if (!effectiveOptions.CanMaximize)
                root.CanMaximize = false;

            if (effectiveOptions.Icon != null)
                root.SetWindowIcon(effectiveOptions.Icon);
            if (effectiveOptions.Backdrop != MacWindowBackdropType.None)
                root.SetBackdrop(effectiveOptions.Backdrop);

            var feedbackHost = new MacFeedbackHost();
            root.FeedbackOverlay = feedbackHost;
            root.AttachPlatformWindow(window);
            configBinding = MacConfig.AttachWindow(root, window);

            // Re-apply explicit caller overrides so global MacConfig defaults do not clobber them.
            if (hasExplicitBackdrop)
                root.SetBackdrop(effectiveOptions.Backdrop);

            if (hasCustomTransitions)
            {
                window.MinimizeEffect = effectiveTransitions.MinimizeEffect;
                window.MinimizeEffectDurationMs = effectiveTransitions.DurationMs;
                window.MaximizeEffect = effectiveTransitions.MaximizeEffect;
                window.MaximizeEffectDurationMs = effectiveTransitions.MaximizeDurationMs;
            }

            MacElement content = contentFactory(root);
            root.Content = content;

            // Register BEFORE invoking configure so any window.Closed handler subscribed by configure
            // executes AFTER MacWindowManager removes the closed window from Windows.
            managed = RegisterExistingWindowInternal(
                root,
                window,
                feedbackHost,
                binding: configBinding,
                isModal: effectiveOptions.IsModal,
                owner: owner,
                ownsWindow: true,
                explicitHost: explicitHost);

            if (!managed.IsClosed)
                configure?.Invoke(root, window);

            if (!managed.IsClosed)
                window.Show();
            return managed;
        }
        catch
        {
            try
            {
                root.DetachPlatformWindow();
            }
            catch
            {
                // Preserve original failure from contentFactory / configure / Show
            }

            if (managed != null)
            {
                try
                {
                    UnregisterWindow(managed, raiseClosedEvent: true, evaluateShutdown: false);
                }
                catch
                {
                    // Preserve original failure from contentFactory / configure / Show
                }
            }
            else
            {
                try
                {
                    configBinding?.Dispose();
                }
                catch
                {
                    // Best-effort binding cleanup on failed open
                }

                try
                {
                    window.Dispose();
                }
                catch
                {
                    // Best-effort native window disposal on failed open
                }
            }

            throw;
        }
    }

    /// <summary>
    /// Opens a new modal dialog window using the provided <see cref="MacWindowOptions"/>.
    /// </summary>
    /// <param name="options">Dialog window options (modal flag is automatically enabled).</param>
    /// <param name="contentFactory">Factory invoked with the created <see cref="MacWindowRoot"/> to build dialog content.</param>
    /// <param name="owner">Optional owner <see cref="MacWindowRoot"/>; defaults to the currently active window root when <see langword="null"/>.</param>
    /// <param name="configure">Optional post-registration callback allowing additional customization before the dialog is shown.</param>
    /// <returns>The live <see cref="MacManagedWindow"/> handle tracking the opened modal dialog.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="contentFactory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when no <see cref="IPlatformHost"/> is bound.</exception>
    public static MacManagedWindow OpenDialog(
        MacWindowOptions options,
        Func<MacWindowRoot, MacElement> contentFactory,
        MacWindowRoot? owner = null,
        Action<MacWindowRoot, IPlatformWindow>? configure = null)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        return Open(
            options,
            contentFactory,
            owner: owner ?? ActiveWindow?.Root ?? MacUIContext.Root,
            modal: true,
            configure: configure);
    }

    /// <summary>
    /// Opens a centered non-resizable modal dialog window with the specified title and dimensions.
    /// </summary>
    /// <param name="title">Dialog title bar text.</param>
    /// <param name="contentFactory">Factory invoked with the created <see cref="MacWindowRoot"/> to build dialog content.</param>
    /// <param name="width">Logical dialog width in DIPs (clamped to a minimum of <c>220</c>).</param>
    /// <param name="height">Logical dialog height in DIPs (clamped to a minimum of <c>140</c>).</param>
    /// <param name="owner">Optional owner <see cref="MacWindowRoot"/>; defaults to the currently active window root when <see langword="null"/>.</param>
    /// <param name="configure">Optional post-registration callback allowing additional customization before the dialog is shown.</param>
    /// <returns>The live <see cref="MacManagedWindow"/> handle tracking the opened modal dialog.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="contentFactory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when no <see cref="IPlatformHost"/> is bound.</exception>
    public static MacManagedWindow OpenDialog(
        string title,
        Func<MacWindowRoot, MacElement> contentFactory,
        int width = 520,
        int height = 380,
        MacWindowRoot? owner = null,
        Action<MacWindowRoot, IPlatformWindow>? configure = null)
    {
        if (contentFactory == null)
            throw new ArgumentNullException(nameof(contentFactory));

        int safeW = Math.Max(220, width);
        int safeH = Math.Max(140, height);
        var options = new MacWindowOptions
        {
            Title = title ?? string.Empty,
            Width = safeW,
            Height = safeH,
            MinWidth = Math.Min(safeW, 220),
            MinHeight = Math.Min(safeH, 140),
            Resizable = false,
            StartCentered = true,
            BorderlessCustomChrome = true,
            TitleBarHeight = (int)MacTitleBar.DefaultHeight,
            Backdrop = MacConfig.Backdrop
        };

        return OpenDialog(options, contentFactory, owner, configure);
    }

    /// <summary>
    /// Opens a modal dialog window using the currently bound <see cref="IPlatformHost"/> and
    /// asynchronously awaits a typed result supplied via the thread-safe completion callback passed to
    /// <paramref name="contentFactory"/>. Closing the dialog without invoking the completion callback
    /// resolves with <see langword="default"/>; cancelling <paramref name="cancellationToken"/> closes
    /// the dialog and cancels the returned task.
    /// </summary>
    /// <typeparam name="TResult">Type of the result produced when the dialog completes.</typeparam>
    /// <param name="options">Dialog window creation options.</param>
    /// <param name="contentFactory">Factory receiving the dialog <see cref="MacWindowRoot"/> and a thread-safe completion callback that closes the dialog with a result.</param>
    /// <param name="cancellationToken">Optional cancellation token that dismisses the dialog and cancels the returned task.</param>
    /// <returns>A task resolving to the supplied <typeparamref name="TResult"/>, or <see langword="default"/> if dismissed without completing.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="contentFactory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when no <see cref="IPlatformHost"/> is bound.</exception>
    public static Task<TResult?> ShowDialogAsync<TResult>(
        MacWindowOptions options,
        Func<MacWindowRoot, Action<TResult?>, MacElement> contentFactory,
        CancellationToken cancellationToken = default)
    {
        return ShowDialogCoreAsync(
            explicitHost: null,
            options,
            contentFactory,
            owner: null,
            configure: null,
            cancellationToken);
    }

    /// <summary>
    /// Opens a modal dialog window hosted by an explicit <paramref name="host"/> (without modifying
    /// the globally bound <see cref="Host"/>) and asynchronously awaits a typed result.
    /// Ideal for deterministic headless unit testing and isolated multi-host scenarios.
    /// </summary>
    /// <typeparam name="TResult">Type of the result produced when the dialog completes.</typeparam>
    /// <param name="host">Explicit platform host used to create and dispatch the dialog window.</param>
    /// <param name="options">Dialog window creation options.</param>
    /// <param name="contentFactory">Factory receiving the dialog <see cref="MacWindowRoot"/> and a thread-safe completion callback that closes the dialog with a result.</param>
    /// <param name="cancellationToken">Optional cancellation token that dismisses the dialog and cancels the returned task.</param>
    /// <returns>A task resolving to the supplied <typeparamref name="TResult"/>, or <see langword="default"/> if dismissed without completing.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="host"/>, <paramref name="options"/>, or <paramref name="contentFactory"/> is <see langword="null"/>.</exception>
    public static Task<TResult?> ShowDialogAsync<TResult>(
        IPlatformHost host,
        MacWindowOptions options,
        Func<MacWindowRoot, Action<TResult?>, MacElement> contentFactory,
        CancellationToken cancellationToken = default)
    {
        if (host == null)
            throw new ArgumentNullException(nameof(host));

        return ShowDialogCoreAsync(
            explicitHost: host,
            options,
            contentFactory,
            owner: null,
            configure: null,
            cancellationToken);
    }

    /// <summary>
    /// Opens a modal dialog window with an explicit <paramref name="owner"/>, optional custom
    /// <paramref name="host"/>, and optional <paramref name="configure"/> callback, asynchronously
    /// awaiting a typed result.
    /// </summary>
    /// <typeparam name="TResult">Type of the result produced when the dialog completes.</typeparam>
    /// <param name="options">Dialog window creation options.</param>
    /// <param name="contentFactory">Factory receiving the dialog <see cref="MacWindowRoot"/> and a thread-safe completion callback that closes the dialog with a result.</param>
    /// <param name="owner">Optional owner <see cref="MacWindowRoot"/>; falls back to the active window root when <see langword="null"/>.</param>
    /// <param name="host">Optional explicit <see cref="IPlatformHost"/>; falls back to <see cref="Host"/> or <see cref="MacUIContext.Host"/> when <see langword="null"/>.</param>
    /// <param name="configure">Optional post-registration callback invoked before the dialog window is shown.</param>
    /// <param name="cancellationToken">Optional cancellation token that dismisses the dialog and cancels the returned task.</param>
    /// <returns>A task resolving to the supplied <typeparamref name="TResult"/>, or <see langword="default"/> if dismissed without completing.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> or <paramref name="contentFactory"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when neither <paramref name="host"/> nor a globally bound <see cref="IPlatformHost"/> is available.</exception>
    public static Task<TResult?> ShowDialogAsync<TResult>(
        MacWindowOptions options,
        Func<MacWindowRoot, Action<TResult?>, MacElement> contentFactory,
        MacWindowRoot? owner,
        IPlatformHost? host = null,
        Action<MacWindowRoot, IPlatformWindow>? configure = null,
        CancellationToken cancellationToken = default)
    {
        return ShowDialogCoreAsync(
            explicitHost: host,
            options,
            contentFactory,
            owner: owner,
            configure: configure,
            cancellationToken);
    }

    private static Task<TResult?> ShowDialogCoreAsync<TResult>(
        IPlatformHost? explicitHost,
        MacWindowOptions options,
        Func<MacWindowRoot, Action<TResult?>, MacElement> contentFactory,
        MacWindowRoot? owner,
        Action<MacWindowRoot, IPlatformWindow>? configure,
        CancellationToken cancellationToken)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));
        if (contentFactory == null)
            throw new ArgumentNullException(nameof(contentFactory));

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<TResult?>(cancellationToken);

        IPlatformHost? resolvedHost = explicitHost ?? Host ?? MacUIContext.Host;
        if (resolvedHost == null)
        {
            throw new InvalidOperationException(
                "MacWindowManager is not bound to an IPlatformHost. Call MacWindowManager.BindHost(host) or launch via MacApp.Create().Run().");
        }

        MacWindowRoot? effectiveOwner = owner ?? ActiveWindow?.Root ?? MacUIContext.Root;
        bool hasOwner = effectiveOwner != null || options.OwnerHandle != IntPtr.Zero;
        bool modal = hasOwner || options.IsModal;

        var session = new DialogSession<TResult>(Thread.CurrentThread.ManagedThreadId);
        session.RegisterCancellation(cancellationToken);

        Action? detachClosed = null;
        MacManagedWindow managed;
        try
        {
            managed = OpenCore(
                explicitHost: resolvedHost,
                options: options,
                contentFactory: root => contentFactory(root, session.Complete),
                owner: effectiveOwner,
                modal: modal,
                configure: (root, window) =>
                {
                    Action? onDialogClosed = null;
                    onDialogClosed = () =>
                    {
                        Action? handler = Interlocked.Exchange(ref onDialogClosed, null);
                        if (handler != null)
                            window.Closed -= handler;
                        session.OnWindowClosed();
                    };

                    detachClosed = () =>
                    {
                        Action? handler = Interlocked.Exchange(ref onDialogClosed, null);
                        if (handler != null)
                            window.Closed -= handler;
                    };

                    window.Closed += onDialogClosed;
                    session.AttachWindow(window, resolvedHost);
                    configure?.Invoke(root, window);
                });
        }
        catch
        {
            detachClosed?.Invoke();
            session.DisposeRegistration();
            throw;
        }

        managed.AddBinding(new CallbackDisposable(() =>
        {
            detachClosed?.Invoke();
            session.OnWindowClosed();
        }));

        session.AttachManaged(managed, resolvedHost);
        if (managed.IsClosed)
        {
            detachClosed?.Invoke();
            session.OnWindowClosed();
        }

        return session.Task;
    }

    /// <summary>
    /// Requests all currently managed windows (secondary and modal windows first) to close,
    /// honoring <see cref="MacWindowClosingEventArgs.Cancel"/> so windows that cancel closing
    /// remain open and undisposed.
    /// </summary>
    public static void CloseAll()
    {
        MacManagedWindow[] snapshot;
        lock (Sync)
            snapshot = ManagedWindows.ToArray();

        for (int i = snapshot.Length - 1; i >= 0; i--)
        {
            MacManagedWindow managed = snapshot[i];
            if (managed.IsClosed)
            {
                if (IsTracked(managed))
                    HandleManagedWindowClosed(managed);
                continue;
            }

            bool closingCancelled = false;
            bool observerAttached = false;
            Action<MacWindowClosingEventArgs> closingObserver = args =>
            {
                if (args != null && args.Cancel)
                    closingCancelled = true;
            };

            try
            {
                managed.Window.Closing += closingObserver;
                observerAttached = true;
                managed.Close();
            }
            catch
            {
                // Continue closing remaining windows cleanly
            }
            finally
            {
                if (observerAttached)
                {
                    try
                    {
                        managed.Window.Closing -= closingObserver;
                    }
                    catch
                    {
                        // Best-effort unsubscribe if native window was already disposed
                    }
                }
            }

            if (!closingCancelled && managed.IsClosed && IsTracked(managed))
            {
                HandleManagedWindowClosed(managed);
            }
        }
    }

    /// <summary>
    /// Requests or clears OS user-attention window flashing (such as Windows <c>FlashWindowEx</c> or
    /// Linux EWMH <c>_NET_WM_STATE_DEMANDS_ATTENTION</c>) when the platform window implements
    /// <see cref="IWindowAttentionCapability"/>.
    /// </summary>
    /// <param name="window">Target platform window, or <see langword="null"/>.</param>
    /// <param name="mode">Flash behavior mode (defaults to <see cref="MacWindowFlashMode.UntilForeground"/>).</param>
    /// <param name="count">Requested flash count when applicable (negative values are clamped to <c>0</c>).</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="window"/> implements <see cref="IWindowAttentionCapability"/>
    /// and the flash request was dispatched; otherwise <see langword="false"/>.
    /// </returns>
    public static bool FlashWindow(
        IPlatformWindow? window,
        MacWindowFlashMode mode = MacWindowFlashMode.UntilForeground,
        int count = 3)
    {
        if (window is not IWindowAttentionCapability attention)
            return false;

        attention.FlashWindow(mode, Math.Max(0, count));
        return true;
    }

    /// <summary>
    /// Requests or clears OS user-attention window flashing for the platform window attached to
    /// <paramref name="root"/>.
    /// </summary>
    /// <param name="root">Target window root, or <see langword="null"/>.</param>
    /// <param name="mode">Flash behavior mode (defaults to <see cref="MacWindowFlashMode.UntilForeground"/>).</param>
    /// <param name="count">Requested flash count when applicable (negative values are clamped to <c>0</c>).</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="root"/> is attached to a window implementing
    /// <see cref="IWindowAttentionCapability"/> and the flash request was dispatched; otherwise <see langword="false"/>.
    /// </returns>
    public static bool FlashWindow(
        MacWindowRoot? root,
        MacWindowFlashMode mode = MacWindowFlashMode.UntilForeground,
        int count = 3)
    {
        return FlashWindow(root?.AttachedWindow, mode, count);
    }

    /// <summary>
    /// Sets or clears an OS taskbar overlay badge icon (such as Windows <c>ITaskbarList3::SetOverlayIcon</c>)
    /// when the platform window implements <see cref="IWindowAttentionCapability"/>.
    /// </summary>
    /// <param name="window">Target platform window, or <see langword="null"/>.</param>
    /// <param name="badgeIcon">Overlay badge image, or <see langword="null"/> to clear the current overlay icon.</param>
    /// <param name="description">Optional accessibility description for the overlay badge.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="window"/> implements <see cref="IWindowAttentionCapability"/>
    /// and the overlay icon update was dispatched; otherwise <see langword="false"/>.
    /// </returns>
    public static bool SetTaskbarOverlayIcon(
        IPlatformWindow? window,
        MacImageSource? badgeIcon,
        string? description = null)
    {
        if (window is not IWindowAttentionCapability attention)
            return false;

        attention.SetTaskbarOverlayIcon(badgeIcon, description);
        return true;
    }

    /// <summary>
    /// Sets or clears an OS taskbar overlay badge icon for the platform window attached to
    /// <paramref name="root"/>.
    /// </summary>
    /// <param name="root">Target window root, or <see langword="null"/>.</param>
    /// <param name="badgeIcon">Overlay badge image, or <see langword="null"/> to clear the current overlay icon.</param>
    /// <param name="description">Optional accessibility description for the overlay badge.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="root"/> is attached to a window implementing
    /// <see cref="IWindowAttentionCapability"/> and the overlay icon update was dispatched; otherwise <see langword="false"/>.
    /// </returns>
    public static bool SetTaskbarOverlayIcon(
        MacWindowRoot? root,
        MacImageSource? badgeIcon,
        string? description = null)
    {
        return SetTaskbarOverlayIcon(root?.AttachedWindow, badgeIcon, description);
    }

    /// <summary>
    /// Updates dynamic maximum logical window size constraints in DIPs when the platform window implements
    /// <see cref="IWindowSizeConstraintsCapability"/>. Negative values are clamped to <c>0</c> (unconstrained).
    /// </summary>
    /// <param name="window">Target platform window, or <see langword="null"/>.</param>
    /// <param name="maxWidth">Maximum logical width in DIPs, or <c>0</c> for unconstrained.</param>
    /// <param name="maxHeight">Maximum logical height in DIPs, or <c>0</c> for unconstrained.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="window"/> implements <see cref="IWindowSizeConstraintsCapability"/>
    /// and the constraints were updated; otherwise <see langword="false"/>.
    /// </returns>
    public static bool SetMaxWindowSize(IPlatformWindow? window, int maxWidth, int maxHeight)
    {
        if (window is not IWindowSizeConstraintsCapability constraints)
            return false;

        constraints.MaxWidth = Math.Max(0, maxWidth);
        constraints.MaxHeight = Math.Max(0, maxHeight);
        return true;
    }

    /// <summary>
    /// Updates dynamic maximum logical window size constraints in DIPs for the platform window attached to
    /// <paramref name="root"/>. Negative values are clamped to <c>0</c> (unconstrained).
    /// </summary>
    /// <param name="root">Target window root, or <see langword="null"/>.</param>
    /// <param name="maxWidth">Maximum logical width in DIPs, or <c>0</c> for unconstrained.</param>
    /// <param name="maxHeight">Maximum logical height in DIPs, or <c>0</c> for unconstrained.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="root"/> is attached to a window implementing
    /// <see cref="IWindowSizeConstraintsCapability"/> and the constraints were updated; otherwise <see langword="false"/>.
    /// </returns>
    public static bool SetMaxWindowSize(MacWindowRoot? root, int maxWidth, int maxHeight)
    {
        return SetMaxWindowSize(root?.AttachedWindow, maxWidth, maxHeight);
    }

    /// <summary>
    /// Reads the current dynamic maximum logical window size constraints in DIPs from an
    /// <see cref="IPlatformWindow"/> implementing <see cref="IWindowSizeConstraintsCapability"/>.
    /// </summary>
    /// <param name="window">Target platform window, or <see langword="null"/>.</param>
    /// <returns>
    /// The current <c>(MaxWidth, MaxHeight)</c> constraints in logical DIPs (non-negative, where <c>0</c> means
    /// unconstrained), or <c>(0, 0)</c> when <paramref name="window"/> is <see langword="null"/> or unsupported.
    /// </returns>
    public static (int MaxWidth, int MaxHeight) GetMaxWindowSize(IPlatformWindow? window)
    {
        if (window is not IWindowSizeConstraintsCapability constraints)
            return (0, 0);

        return (Math.Max(0, constraints.MaxWidth), Math.Max(0, constraints.MaxHeight));
    }

    /// <summary>
    /// Reads the current dynamic maximum logical window size constraints in DIPs for the platform window
    /// attached to <paramref name="root"/>.
    /// </summary>
    /// <param name="root">Target window root, or <see langword="null"/>.</param>
    /// <returns>
    /// The current <c>(MaxWidth, MaxHeight)</c> constraints in logical DIPs (non-negative, where <c>0</c> means
    /// unconstrained), or <c>(0, 0)</c> when <paramref name="root"/> is <see langword="null"/>, unattached, or unsupported.
    /// </returns>
    public static (int MaxWidth, int MaxHeight) GetMaxWindowSize(MacWindowRoot? root)
    {
        return GetMaxWindowSize(root?.AttachedWindow);
    }

    private static void HandleWindowActivated(MacManagedWindow managed)
    {
        if (managed.IsClosed)
            return;

        IPlatformHost? currentHost;
        lock (Sync)
        {
            if (managed.IsClosed || !ManagedWindows.Contains(managed))
                return;

            _activeWindow = managed;
            currentHost = _host ?? MacUIContext.Host;
        }

        if (managed.IsClosed)
            return;

        SwitchUiContext(managed, currentHost);
        if (managed.IsClosed)
            SyncUiContextAfterClose(managed, switchedActive: true);
    }

    private static void HandleManagedWindowClosed(MacManagedWindow managed)
    {
        UnregisterWindow(managed, raiseClosedEvent: true, evaluateShutdown: true);
    }

    private static void UnregisterWindow(
        MacManagedWindow managed,
        bool raiseClosedEvent,
        bool evaluateShutdown = true)
    {
        bool wasRemoved;
        bool activeWasManaged;
        bool shouldTriggerShutdown = false;

        lock (Sync)
        {
            wasRemoved = ManagedWindows.Remove(managed);
            if (ManagedWindows.Count == 0 && ManagedWindows.Capacity > 64)
                ManagedWindows.TrimExcess();

            if (wasRemoved && evaluateShutdown)
            {
                shouldTriggerShutdown = EvaluateShutdown(_shutdownMode, _mainWindow, managed.Window, ManagedWindows.Count);
            }

            activeWasManaged = ReferenceEquals(_activeWindow, managed);
            if (activeWasManaged)
            {
                _activeWindow = FindLastLiveWindowLocked();
            }
        }

        try
        {
            managed.Root.DetachPlatformWindow();
        }
        catch
        {
            // Best-effort root detachment so event unsubscription and disposal always complete
        }

        bool firstClose = managed.MarkClosedAndCleanup();

        SyncUiContextAfterClose(managed, switchedActive: activeWasManaged);

        if (raiseClosedEvent && (wasRemoved || firstClose))
        {
            WindowClosed?.Invoke(managed);
        }

        if (raiseClosedEvent && shouldTriggerShutdown)
        {
            ShutdownRequested?.Invoke();
        }
    }

    private static bool IsTracked(MacManagedWindow managed)
    {
        lock (Sync)
            return ManagedWindows.Contains(managed);
    }

    private static MacManagedWindow? FindLastLiveWindowLocked()
    {
        for (int i = ManagedWindows.Count - 1; i >= 0; i--)
        {
            if (!ManagedWindows[i].IsClosed)
                return ManagedWindows[i];
        }

        return null;
    }

    private static void SyncUiContextAfterClose(MacManagedWindow closedWindow, bool switchedActive)
    {
        MacManagedWindow? liveActive;
        IPlatformHost? currentHost;
        lock (Sync)
        {
            if (_activeWindow != null && _activeWindow.IsClosed)
                _activeWindow = FindLastLiveWindowLocked();

            liveActive = _activeWindow;
            currentHost = _host ?? MacUIContext.Host;
        }

        if (liveActive != null && !liveActive.IsClosed)
        {
            if (switchedActive || ReferenceEquals(MacUIContext.Root, closedWindow.Root))
            {
                SwitchUiContext(liveActive, currentHost);
                if (liveActive.IsClosed)
                    MacUIContext.ClearIfRoot(liveActive.Root);
            }
        }
        else
        {
            MacUIContext.ClearIfRoot(closedWindow.Root);
        }
    }

    private static bool EvaluateShutdown(
        MacShutdownMode mode,
        IPlatformWindow? mainWindow,
        IPlatformWindow? closedWindow,
        int remainingOpenWindowCount)
    {
        switch (mode)
        {
            case MacShutdownMode.OnExplicitShutdown:
                return false;
            case MacShutdownMode.OnMainWindowClose:
                return closedWindow != null && ReferenceEquals(closedWindow, mainWindow);
            case MacShutdownMode.OnLastWindowClose:
            default:
                return remainingOpenWindowCount <= 0;
        }
    }

    private static bool HasCustomTransitionOptions(MacWindowTransitionOptions? options)
    {
        if (options == null)
            return false;

        return options.MinimizeEffect != DefaultTransitionOptions.MinimizeEffect ||
               options.DurationMs != DefaultTransitionOptions.DurationMs ||
               options.MaximizeEffect != DefaultTransitionOptions.MaximizeEffect ||
               options.MaximizeDurationMs != DefaultTransitionOptions.MaximizeDurationMs ||
               options.MeshColumns != DefaultTransitionOptions.MeshColumns ||
               options.MeshRows != DefaultTransitionOptions.MeshRows;
    }

    private static MacPlatformOptions ClonePlatformOptions(MacPlatformOptions source)
    {
        RenderBackendType[] preferred = source.PreferredBackends != null && source.PreferredBackends.Count > 0
            ? CopyReadOnlyList(source.PreferredBackends)
            : Array.Empty<RenderBackendType>();
        string[] extraBlacklist = source.AdditionalBlacklistedRenderers != null && source.AdditionalBlacklistedRenderers.Count > 0
            ? CopyReadOnlyList(source.AdditionalBlacklistedRenderers)
            : Array.Empty<string>();

        return new MacPlatformOptions
        {
            PreferredBackends = preferred,
            EnableVulkan = source.EnableVulkan,
            EnableDriverBlacklist = source.EnableDriverBlacklist,
            AdditionalBlacklistedRenderers = extraBlacklist,
            TargetFps = source.TargetFps,
            FrameRateMode = source.FrameRateMode,
            PerformanceMode = source.PerformanceMode,
            RenderOnDemand = source.RenderOnDemand,
            EnablePerMonitorDpi = source.EnablePerMonitorDpi,
            PreferWayland = source.PreferWayland
        };
    }

    private static T[] CopyReadOnlyList<T>(IReadOnlyList<T> source)
    {
        var copy = new T[source.Count];
        for (int i = 0; i < source.Count; i++)
            copy[i] = source[i];
        return copy;
    }

    private static IPlatformWindow? ResolveOwnerWindow(MacWindowRoot owner)
    {
        lock (Sync)
        {
            for (int i = ManagedWindows.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(ManagedWindows[i].Root, owner))
                    return ManagedWindows[i].Window;
            }
        }

        if (ReferenceEquals(MacUIContext.Root, owner) && MacUIContext.Window != null)
            return MacUIContext.Window;

        return owner.AttachedWindow;
    }

    private static void SwitchUiContext(MacManagedWindow managed, IPlatformHost? host)
    {
        MacUIContext.SwitchActive(
            managed.Root,
            toastManager: managed.FeedbackHost?.ToastManager,
            notificationCenter: managed.FeedbackHost?.NotificationCenter,
            drawer: managed.FeedbackHost?.Drawer,
            window: managed.Window,
            host: host);
    }

    private sealed class CallbackDisposable : IDisposable
    {
        private Action? _onDispose;

        public CallbackDisposable(Action onDispose)
        {
            _onDispose = onDispose;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _onDispose, null)?.Invoke();
        }
    }

    private sealed class DialogSession<TResult>
    {
        private readonly object _sync = new();
        private readonly TaskCompletionSource<TResult?> _tcs =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _ownerThreadId;
        private IPlatformWindow? _window;
        private MacManagedWindow? _managed;
        private IPlatformHost? _dispatchHost;
        private CancellationTokenRegistration _cancellationRegistration;
        private bool _hasCancellationRegistration;
        private bool _closeRequested;
        private bool _closeDispatched;
        private bool _isSettled;

        public DialogSession(int ownerThreadId)
        {
            _ownerThreadId = ownerThreadId;
        }

        public Task<TResult?> Task => _tcs.Task;

        public void RegisterCancellation(CancellationToken cancellationToken)
        {
            if (!cancellationToken.CanBeCanceled)
                return;

            CancellationTokenRegistration registration = cancellationToken.Register(
                static state =>
                {
                    var cancellationState = (CancellationState)state!;
                    cancellationState.Session.Cancel(cancellationState.Token);
                },
                new CancellationState(this, cancellationToken),
                useSynchronizationContext: false);

            bool disposeNow;
            lock (_sync)
            {
                if (_isSettled)
                {
                    disposeNow = true;
                }
                else
                {
                    _cancellationRegistration = registration;
                    _hasCancellationRegistration = true;
                    disposeNow = false;
                }
            }

            if (disposeNow)
            {
                registration.Dispose();
            }
        }

        public void AttachWindow(IPlatformWindow window, IPlatformHost? dispatchHost)
        {
            bool shouldCloseNow = false;
            MacManagedWindow? managed;
            lock (_sync)
            {
                if (_isSettled && _closeDispatched)
                    return;

                _window = window;
                _dispatchHost = dispatchHost;
                managed = _managed;
                if (_closeRequested && !_closeDispatched)
                {
                    _closeDispatched = true;
                    shouldCloseNow = true;
                    _window = null;
                    _managed = null;
                    _dispatchHost = null;
                }
            }

            if (shouldCloseNow)
            {
                RequestCloseWindow(window, managed, dispatchHost);
            }
        }

        public void AttachManaged(MacManagedWindow managed, IPlatformHost? dispatchHost)
        {
            bool shouldCloseNow = false;
            IPlatformWindow window;
            lock (_sync)
            {
                if (_isSettled && _closeDispatched)
                    return;

                _managed = managed;
                _window ??= managed.Window;
                _dispatchHost ??= dispatchHost;
                window = _window;
                if (_closeRequested && !_closeDispatched)
                {
                    _closeDispatched = true;
                    shouldCloseNow = true;
                    _window = null;
                    _managed = null;
                    _dispatchHost = null;
                }
            }

            if (shouldCloseNow)
            {
                RequestCloseWindow(window, managed, dispatchHost);
            }
        }

        public void Complete(TResult? result)
        {
            IPlatformWindow? windowToClose = null;
            MacManagedWindow? managedToClose = null;
            IPlatformHost? host = null;
            CancellationTokenRegistration registrationToDispose = default;
            bool shouldDisposeRegistration = false;
            bool shouldCloseNow = false;
            bool firstSettle;

            lock (_sync)
            {
                firstSettle = !_isSettled;
                _isSettled = true;
                _closeRequested = true;

                if (_hasCancellationRegistration)
                {
                    registrationToDispose = _cancellationRegistration;
                    _cancellationRegistration = default;
                    _hasCancellationRegistration = false;
                    shouldDisposeRegistration = true;
                }

                if (!_closeDispatched && (_window != null || _managed != null))
                {
                    _closeDispatched = true;
                    shouldCloseNow = true;
                    windowToClose = _window;
                    managedToClose = _managed;
                    host = _dispatchHost;
                    _window = null;
                    _managed = null;
                    _dispatchHost = null;
                }
            }

            if (shouldDisposeRegistration)
            {
                registrationToDispose.Dispose();
            }

            if (shouldCloseNow)
            {
                RequestCloseWindow(windowToClose, managedToClose, host);
            }

            if (firstSettle)
            {
                _tcs.TrySetResult(result);
            }
        }

        public void Cancel(CancellationToken cancellationToken)
        {
            IPlatformWindow? windowToClose = null;
            MacManagedWindow? managedToClose = null;
            IPlatformHost? host = null;
            CancellationTokenRegistration registrationToDispose = default;
            bool shouldDisposeRegistration = false;
            bool shouldCloseNow = false;
            bool firstSettle;

            lock (_sync)
            {
                firstSettle = !_isSettled;
                _isSettled = true;
                _closeRequested = true;

                if (_hasCancellationRegistration)
                {
                    registrationToDispose = _cancellationRegistration;
                    _cancellationRegistration = default;
                    _hasCancellationRegistration = false;
                    shouldDisposeRegistration = true;
                }

                if (!_closeDispatched && (_window != null || _managed != null))
                {
                    _closeDispatched = true;
                    shouldCloseNow = true;
                    windowToClose = _window;
                    managedToClose = _managed;
                    host = _dispatchHost;
                    _window = null;
                    _managed = null;
                    _dispatchHost = null;
                }
            }

            if (shouldDisposeRegistration)
            {
                registrationToDispose.Dispose();
            }

            if (shouldCloseNow)
            {
                RequestCloseWindow(windowToClose, managedToClose, host);
            }

            if (firstSettle)
            {
                _tcs.TrySetCanceled(cancellationToken);
            }
        }

        public void OnWindowClosed()
        {
            CancellationTokenRegistration registrationToDispose = default;
            bool shouldDisposeRegistration = false;
            bool firstSettle;

            lock (_sync)
            {
                firstSettle = !_isSettled;
                _isSettled = true;
                _closeDispatched = true;
                _window = null;
                _managed = null;
                _dispatchHost = null;

                if (_hasCancellationRegistration)
                {
                    registrationToDispose = _cancellationRegistration;
                    _cancellationRegistration = default;
                    _hasCancellationRegistration = false;
                    shouldDisposeRegistration = true;
                }
            }

            if (shouldDisposeRegistration)
            {
                registrationToDispose.Dispose();
            }

            if (firstSettle)
            {
                TResult? defaultResult = default;
                _tcs.TrySetResult(defaultResult);
            }
        }

        public void DisposeRegistration()
        {
            CancellationTokenRegistration registrationToDispose = default;
            bool shouldDisposeRegistration = false;

            lock (_sync)
            {
                _isSettled = true;
                _closeDispatched = true;
                _window = null;
                _managed = null;
                _dispatchHost = null;
                if (_hasCancellationRegistration)
                {
                    registrationToDispose = _cancellationRegistration;
                    _cancellationRegistration = default;
                    _hasCancellationRegistration = false;
                    shouldDisposeRegistration = true;
                }
            }

            if (shouldDisposeRegistration)
            {
                registrationToDispose.Dispose();
            }
        }

        private void RequestCloseWindow(
            IPlatformWindow? window,
            MacManagedWindow? managed,
            IPlatformHost? dispatchHost)
        {
            if (window == null && managed == null)
                return;

            bool canCloseDirectly = MacDispatcher.CheckAccess() ||
                (dispatchHost != null &&
                 !ReferenceEquals(dispatchHost, MacDispatcher.CurrentHost) &&
                 Thread.CurrentThread.ManagedThreadId == _ownerThreadId);

            if (canCloseDirectly)
            {
                CloseWindowSafe(window, managed);
                return;
            }

            try
            {
                if (dispatchHost != null)
                {
                    dispatchHost.PostToUiThread(() => CloseWindowSafe(window, managed));
                }
                else
                {
                    MacDispatcher.Post(() => CloseWindowSafe(window, managed));
                }
            }
            catch (ObjectDisposedException)
            {
                // Host already disposed during shutdown.
            }
            catch
            {
                // Best-effort cross-thread dialog dismissal.
            }
        }

        private static void CloseWindowSafe(IPlatformWindow? window, MacManagedWindow? managed)
        {
            try
            {
                if (managed != null)
                {
                    if (!managed.IsClosed)
                        managed.Close();
                }
                else if (window != null)
                {
                    window.Close();
                }
            }
            catch
            {
                // Best-effort dialog dismissal when already closed or disposed.
            }
        }

        private sealed class CancellationState
        {
            public CancellationState(DialogSession<TResult> session, CancellationToken token)
            {
                Session = session;
                Token = token;
            }

            public DialogSession<TResult> Session { get; }
            public CancellationToken Token { get; }
        }
    }
}
