using System.Threading;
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

    public MacWindowRoot Root { get; }

    public IPlatformWindow Window { get; }

    public MacFeedbackHost? FeedbackHost { get; }

    public bool IsModal { get; }

    public MacWindowRoot? Owner { get; }

    public bool IsClosed => Volatile.Read(ref _closedFlag) != 0;

    public bool IsActive => !IsClosed && Window.IsActive;

    /// <summary>
    /// Attaches an additional <see cref="IDisposable"/> resource or subscription to be disposed
    /// automatically when this managed window closes.
    /// </summary>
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

        Window.Close();
    }

    internal void SetEventDetacher(Action detachEvents)
    {
        _detachEvents = detachEvents;
    }

    internal bool MarkClosedAndCleanup()
    {
        bool firstClose = Interlocked.Exchange(ref _closedFlag, 1) == 0;
        DisposeInternal(notifyManager: false);
        return firstClose;
    }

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
        detach?.Invoke();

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
/// Centralized multi-window coordinator managing secondary tool windows, modal dialogs,
/// lifecycle cleanup, and automatic <see cref="MacUIContext"/> switching when windows gain focus.
/// </summary>
public static class MacWindowManager
{
    private static readonly object Sync = new();
    private static readonly List<MacManagedWindow> ManagedWindows = new();
    private static readonly MacWindowTransitionOptions DefaultTransitionOptions = new();
    private static IPlatformHost? _host;
    private static MacManagedWindow? _activeWindow;
    private static MacPlatformOptions? _defaultPlatformOptions;

    /// <summary>
    /// Raised whenever a managed window is registered or opened.
    /// </summary>
    public static event Action<MacManagedWindow>? WindowOpened;

    /// <summary>
    /// Raised whenever a managed window closes or is disposed.
    /// </summary>
    public static event Action<MacManagedWindow>? WindowClosed;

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
    /// Binds the active <see cref="IPlatformHost"/> used by <see cref="Open"/> and <see cref="OpenDialog(MacWindowOptions, Func{MacWindowRoot, MacElement}, MacWindowRoot?, Action{MacWindowRoot, IPlatformWindow}?)"/>.
    /// </summary>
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
        }
    }

    /// <summary>
    /// Configures the default <see cref="MacPlatformOptions"/> template (preferred rendering backends,
    /// Vulkan, driver blacklist, HiDPI, and Wayland preference) inherited by windows created via
    /// <see cref="Open"/> and <see cref="OpenDialog(MacWindowOptions, Func{MacWindowRoot, MacElement}, MacWindowRoot?, Action{MacWindowRoot, IPlatformWindow}?)"/>.
    /// Automatically populated by <see cref="MacAppBuilder.Run"/>.
    /// </summary>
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
    public static MacManagedWindow RegisterExistingWindow(
        MacWindowRoot root,
        IPlatformWindow window,
        MacFeedbackHost? feedbackHost = null,
        IDisposable? binding = null,
        bool isModal = false,
        MacWindowRoot? owner = null,
        bool ownsWindow = false)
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

        window.ActivationChanged += onActivationChanged;
        window.Closed += onClosed;
        managed.SetEventDetacher(() =>
        {
            window.ActivationChanged -= onActivationChanged;
            window.Closed -= onClosed;
        });

        bool shouldSwitchContext;
        IPlatformHost? currentHost;
        lock (Sync)
        {
            ManagedWindows.Add(managed);
            shouldSwitchContext = _activeWindow == null || window.IsActive;
            if (shouldSwitchContext)
                _activeWindow = managed;
            currentHost = _host ?? MacUIContext.Host;
        }

        if (shouldSwitchContext)
        {
            SwitchUiContext(managed, currentHost);
        }

        WindowOpened?.Invoke(managed);
        return managed;
    }

    /// <summary>
    /// Opens a new managed secondary window hosted by the currently bound <see cref="IPlatformHost"/>,
    /// wires <see cref="MacConfig"/>, <see cref="MacFeedbackHost"/>, and <see cref="MacUIContext"/> activation tracking,
    /// and shows the native window immediately.
    /// </summary>
    public static MacManagedWindow Open(
        MacWindowOptions options,
        Func<MacWindowRoot, MacElement> contentFactory,
        MacWindowRoot? owner = null,
        bool modal = false,
        Action<MacWindowRoot, IPlatformWindow>? configure = null)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));
        if (contentFactory == null)
            throw new ArgumentNullException(nameof(contentFactory));

        IPlatformHost? host = Host ?? MacUIContext.Host;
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
            managed = RegisterExistingWindow(
                root,
                window,
                feedbackHost,
                binding: configBinding,
                isModal: effectiveOptions.IsModal,
                owner: owner,
                ownsWindow: true);

            configure?.Invoke(root, window);

            if (!managed.IsClosed)
                window.Show();
            return managed;
        }
        catch
        {
            root.DetachPlatformWindow();
            if (managed != null)
            {
                try
                {
                    UnregisterWindow(managed, raiseClosedEvent: true);
                }
                catch
                {
                    // Preserve original failure from contentFactory / configure / Show
                }
            }
            else
            {
                configBinding?.Dispose();
                window.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Opens a new modal dialog window using the provided <see cref="MacWindowOptions"/>.
    /// </summary>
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
    public static MacManagedWindow OpenDialog(
        string title,
        Func<MacWindowRoot, MacElement> contentFactory,
        int width = 520,
        int height = 380,
        MacWindowRoot? owner = null,
        Action<MacWindowRoot, IPlatformWindow>? configure = null)
    {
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
                HandleManagedWindowClosed(managed);
                continue;
            }

            bool closingCancelled = false;
            Action<MacWindowClosingEventArgs> closingObserver = args =>
            {
                if (args != null && args.Cancel)
                    closingCancelled = true;
            };

            managed.Window.Closing += closingObserver;
            try
            {
                managed.Close();
            }
            catch
            {
                // Continue closing remaining windows cleanly
            }
            finally
            {
                managed.Window.Closing -= closingObserver;
            }

            if (!closingCancelled && managed.IsClosed)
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
            if (!ManagedWindows.Contains(managed))
                return;

            _activeWindow = managed;
            currentHost = _host ?? MacUIContext.Host;
        }

        SwitchUiContext(managed, currentHost);
    }

    private static void HandleManagedWindowClosed(MacManagedWindow managed)
    {
        UnregisterWindow(managed, raiseClosedEvent: true);
    }

    private static void UnregisterWindow(MacManagedWindow managed, bool raiseClosedEvent)
    {
        bool wasRemoved;
        MacManagedWindow? fallbackActive = null;
        IPlatformHost? currentHost;

        lock (Sync)
        {
            wasRemoved = ManagedWindows.Remove(managed);
            currentHost = _host ?? MacUIContext.Host;

            if (ReferenceEquals(_activeWindow, managed))
            {
                _activeWindow = ManagedWindows.Count > 0
                    ? ManagedWindows[ManagedWindows.Count - 1]
                    : null;
                fallbackActive = _activeWindow;
            }
        }

        managed.Root.DetachPlatformWindow();
        bool firstClose = managed.MarkClosedAndCleanup();

        if (fallbackActive != null)
        {
            SwitchUiContext(fallbackActive, currentHost);
        }
        else if (wasRemoved && ActiveWindow == null)
        {
            MacUIContext.ClearIfRoot(managed.Root);
        }

        if (raiseClosedEvent && (wasRemoved || firstClose))
        {
            WindowClosed?.Invoke(managed);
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
}
