using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Facades;

/// <summary>
/// Full-viewport composite overlay container automatically mounted onto <see cref="MacWindowRoot.FeedbackOverlay"/>
/// by <see cref="MacAppBuilder"/> and <see cref="MacWindowManager"/> to host window-level <see cref="MacDrawer"/>,
/// <see cref="MacNotificationCenter"/>, and <see cref="MacToastManager"/> feedback layers (with optional wrapped
/// <see cref="Content"/>) without blocking pointer hit-testing outside active overlays.
/// </summary>
public sealed class MacFeedbackHost : MacElement
{
    private MacElement? _content;

    /// <summary>
    /// Initializes a new <see cref="MacFeedbackHost"/> with embedded drawer, notification center, and toast layers.
    /// </summary>
    /// <param name="content">Optional underlying application content element displayed beneath the overlay layers.</param>
    public MacFeedbackHost(MacElement? content = null)
    {
        Drawer = new MacDrawer();
        NotificationCenter = new MacNotificationCenter();
        ToastManager = new MacToastManager();

        AddChild(Drawer);
        AddChild(NotificationCenter);
        AddChild(ToastManager);

        if (content != null)
            Content = content;
    }

    /// <summary>
    /// Gets or sets optional application content displayed beneath the feedback overlay layers.
    /// May be <see langword="null"/> when this host is mounted directly on <see cref="MacWindowRoot.FeedbackOverlay"/>.
    /// </summary>
    public MacElement? Content
    {
        get => _content;
        set
        {
            if (ReferenceEquals(_content, value))
                return;

            if (_content != null)
                RemoveChild(_content);

            _content = value;
            if (_content != null)
                InsertChild(0, _content);

            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Gets the window-level sliding <see cref="MacDrawer"/> hosted by this overlay container.
    /// </summary>
    public MacDrawer Drawer { get; }

    /// <summary>
    /// Gets the window-level <see cref="MacNotificationCenter"/> hosting top-right notification banners.
    /// </summary>
    public MacNotificationCenter NotificationCenter { get; }

    /// <summary>
    /// Gets the window-level <see cref="MacToastManager"/> hosting top-center floating toast pills.
    /// </summary>
    public MacToastManager ToastManager { get; }

    protected override bool CanCullSubtreeByBounds => false;

    /// <summary>
    /// Gets a value indicating whether any hosted feedback layer (<see cref="ToastManager"/>,
    /// <see cref="NotificationCenter"/>, or <see cref="Drawer"/>) currently has an active animation.
    /// </summary>
    public override bool HasActiveAnimation =>
        ToastManager.HasActiveAnimation ||
        NotificationCenter.HasActiveAnimation ||
        Drawer.HasActiveAnimation;

    /// <summary>
    /// Returns <see langword="null"/> so the framework delegates wake scheduling directly to the child feedback layers.
    /// </summary>
    /// <returns>Always <see langword="null"/>.</returns>
    public override double? GetNextAnimationWakeDelaySeconds() => null;

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        // Hit-test interactive overlay layers front-to-back only.
        // Empty transparent background returns null so underlying TitleBar/Sidebar/Content remain clickable.
        if (ToastManager.IsVisible)
        {
            MacElement? toastHit = ToastManager.HitTest(localPoint);
            if (toastHit != null)
                return toastHit;
        }

        if (NotificationCenter.IsVisible)
        {
            MacElement? notificationHit = NotificationCenter.HitTest(localPoint);
            if (notificationHit != null)
                return notificationHit;
        }

        if (Drawer.IsVisible)
        {
            MacElement? drawerHit = Drawer.HitTest(localPoint);
            if (drawerHit != null)
                return drawerHit;
        }

        if (_content != null && _content.IsVisible)
        {
            MacElement? contentHit = _content.HitTest(localPoint);
            if (contentHit != null)
                return contentHit;
        }

        return null;
    }

    protected override bool HitTestSelf(MacPoint point) => false;

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacSize contentDesired = MacSize.Zero;
        if (_content != null && _content.IsVisible)
            contentDesired = _content.Measure(availableSize);

        Drawer.Measure(availableSize);
        NotificationCenter.Measure(availableSize);
        ToastManager.Measure(availableSize);

        float w = float.IsInfinity(availableSize.Width) ? contentDesired.Width : availableSize.Width;
        float h = float.IsInfinity(availableSize.Height) ? contentDesired.Height : availableSize.Height;
        return new MacSize(w, h);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        if (_content != null && _content.IsVisible)
            _content.Arrange(bounds);

        Drawer.Arrange(bounds);
        NotificationCenter.Arrange(bounds);
        ToastManager.Arrange(bounds);
    }
}

/// <summary>
/// Holds the active window shell and feedback hosts used by <see cref="MacMessage"/>,
/// <see cref="MacNotification"/>, <see cref="MacModal"/>, and <see cref="MacDrawerHost"/>.
/// Automatically registered by <see cref="MacAppBuilder"/> or manually via <see cref="Register"/>.
/// </summary>
public static class MacUIContext
{
    private static readonly object Sync = new();
    private static ContextState _current = ContextState.Empty;
    private static int _nextToken;

    /// <summary>
    /// Gets the currently active <see cref="MacWindowRoot"/>, or <see langword="null"/> when unregistered.
    /// </summary>
    public static MacWindowRoot? Root
    {
        get
        {
            lock (Sync)
                return _current.Root;
        }
    }

    /// <summary>
    /// Gets the currently active <see cref="MacToastManager"/> used by <see cref="MacMessage"/>, or <see langword="null"/> when unavailable.
    /// </summary>
    public static MacToastManager? ToastManager
    {
        get
        {
            lock (Sync)
                return _current.ToastManager;
        }
    }

    /// <summary>
    /// Gets the currently active <see cref="MacNotificationCenter"/> used by <see cref="MacNotification"/>, or <see langword="null"/> when unavailable.
    /// </summary>
    public static MacNotificationCenter? NotificationCenter
    {
        get
        {
            lock (Sync)
                return _current.NotificationCenter;
        }
    }

    /// <summary>
    /// Gets the currently active <see cref="MacDrawer"/> used by <see cref="MacDrawerHost"/>, or <see langword="null"/> when unavailable.
    /// </summary>
    public static MacDrawer? Drawer
    {
        get
        {
            lock (Sync)
                return _current.Drawer;
        }
    }

    /// <summary>
    /// Gets the currently active native <see cref="IPlatformWindow"/>, or <see langword="null"/> when running headless or unregistered.
    /// </summary>
    public static IPlatformWindow? Window
    {
        get
        {
            lock (Sync)
                return _current.Window;
        }
    }

    /// <summary>
    /// Gets the currently active <see cref="IPlatformHost"/>, or <see langword="null"/> when running headless or unregistered.
    /// </summary>
    public static IPlatformHost? Host
    {
        get
        {
            lock (Sync)
                return _current.Host;
        }
    }

    /// <summary>
    /// Gets a value indicating whether an active <see cref="MacWindowRoot"/> is currently registered.
    /// </summary>
    public static bool IsRegistered => Root != null;

    /// <summary>
    /// Registers the active window root and optional overlay managers.
    /// Disposing the returned scope restores the previous context (or clears it when top-level).
    /// </summary>
    /// <param name="root">The active <see cref="MacWindowRoot"/> to register.</param>
    /// <param name="toastManager">Optional <see cref="MacToastManager"/> for <see cref="MacMessage"/> calls.</param>
    /// <param name="notificationCenter">Optional <see cref="MacNotificationCenter"/> for <see cref="MacNotification"/> calls.</param>
    /// <param name="drawer">Optional <see cref="MacDrawer"/> for <see cref="MacDrawerHost"/> calls.</param>
    /// <param name="window">Optional native <see cref="IPlatformWindow"/> hosting <paramref name="root"/>.</param>
    /// <param name="host">Optional <see cref="IPlatformHost"/> managing the window event loop.</param>
    /// <returns>An <see cref="IDisposable"/> scope handle that restores the previous context on disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static IDisposable Register(
        MacWindowRoot root,
        MacToastManager? toastManager = null,
        MacNotificationCenter? notificationCenter = null,
        MacDrawer? drawer = null,
        IPlatformWindow? window = null,
        IPlatformHost? host = null)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        ContextState previous;
        int token;
        lock (Sync)
        {
            previous = _current;
            token = ++_nextToken;
            _current = new ContextState(token, root, toastManager, notificationCenter, drawer, window, host);
        }

        return new RegistrationScope(token, previous);
    }

    /// <summary>
    /// Clears all active window and feedback references.
    /// </summary>
    public static void Clear()
    {
        lock (Sync)
            _current = ContextState.Empty;
    }

    internal static void SwitchActive(
        MacWindowRoot root,
        MacToastManager? toastManager = null,
        MacNotificationCenter? notificationCenter = null,
        MacDrawer? drawer = null,
        IPlatformWindow? window = null,
        IPlatformHost? host = null)
    {
        if (root == null)
            return;

        lock (Sync)
        {
            int token = ++_nextToken;
            _current = new ContextState(token, root, toastManager, notificationCenter, drawer, window, host);
        }
    }

    internal static void ClearIfRoot(MacWindowRoot root)
    {
        if (root == null)
            return;

        lock (Sync)
        {
            if (ReferenceEquals(_current.Root, root))
                _current = ContextState.Empty;
        }
    }

    internal static ContextState Snapshot()
    {
        lock (Sync)
            return _current;
    }

    private static void RestoreIfCurrent(int token, ContextState previous)
    {
        lock (Sync)
        {
            if (_current.Token == token)
                _current = previous;
        }
    }

    internal readonly struct ContextState
    {
        public static readonly ContextState Empty = new(0, null, null, null, null, null, null);

        public ContextState(
            int token,
            MacWindowRoot? root,
            MacToastManager? toastManager,
            MacNotificationCenter? notificationCenter,
            MacDrawer? drawer,
            IPlatformWindow? window,
            IPlatformHost? host)
        {
            Token = token;
            Root = root;
            ToastManager = toastManager;
            NotificationCenter = notificationCenter;
            Drawer = drawer;
            Window = window;
            Host = host;
        }

        public int Token { get; }
        public MacWindowRoot? Root { get; }
        public MacToastManager? ToastManager { get; }
        public MacNotificationCenter? NotificationCenter { get; }
        public MacDrawer? Drawer { get; }
        public IPlatformWindow? Window { get; }
        public IPlatformHost? Host { get; }
    }

    private sealed class RegistrationScope : IDisposable
    {
        private int _token;
        private readonly ContextState _previous;

        public RegistrationScope(int token, ContextState previous)
        {
            _token = token;
            _previous = previous;
        }

        public void Dispose()
        {
            int token = Interlocked.Exchange(ref _token, 0);
            if (token != 0)
                RestoreIfCurrent(token, _previous);
        }
    }
}

/// <summary>
/// AntdUI-style one-line static facade for top-center floating macOS toast pills (<see cref="MacToastManager"/>).
/// Degrades safely to a no-op returning <see langword="false"/> when no window context is registered.
/// </summary>
public static class MacMessage
{
    /// <summary>
    /// Displays a success toast pill with <see cref="MacAlertSeverity.Success"/> styling.
    /// </summary>
    /// <param name="text">Message text shown inside the toast pill.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>3.0</c>).</param>
    /// <returns><see langword="true"/> if a toast host is registered and the toast was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Success(string text, double durationSeconds = 3.0) =>
        Show(text, MacAlertSeverity.Success, durationSeconds);

    /// <summary>
    /// Displays an informational toast pill with <see cref="MacAlertSeverity.Info"/> styling.
    /// </summary>
    /// <param name="text">Message text shown inside the toast pill.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>3.0</c>).</param>
    /// <returns><see langword="true"/> if a toast host is registered and the toast was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Info(string text, double durationSeconds = 3.0) =>
        Show(text, MacAlertSeverity.Info, durationSeconds);

    /// <summary>
    /// Displays a warning toast pill with <see cref="MacAlertSeverity.Warning"/> styling.
    /// </summary>
    /// <param name="text">Message text shown inside the toast pill.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>3.5</c>).</param>
    /// <returns><see langword="true"/> if a toast host is registered and the toast was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Warning(string text, double durationSeconds = 3.5) =>
        Show(text, MacAlertSeverity.Warning, durationSeconds);

    /// <summary>
    /// Displays an error toast pill with <see cref="MacAlertSeverity.Error"/> styling.
    /// </summary>
    /// <param name="text">Message text shown inside the toast pill.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>4.0</c>).</param>
    /// <returns><see langword="true"/> if a toast host is registered and the toast was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Error(string text, double durationSeconds = 4.0) =>
        Show(text, MacAlertSeverity.Error, durationSeconds);

    /// <summary>
    /// Displays a floating toast pill with the specified severity and lifetime in the active <see cref="MacUIContext"/>.
    /// </summary>
    /// <param name="text">Message text shown inside the toast pill.</param>
    /// <param name="severity">Semantic severity controlling the icon emblem and tint.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>3.0</c>).</param>
    /// <returns><see langword="true"/> if a toast host is registered and the toast was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Show(
        string text,
        MacAlertSeverity severity = MacAlertSeverity.Info,
        double durationSeconds = 3.0)
    {
        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        if (ctx.ToastManager == null)
            return false;

        ctx.ToastManager.Show(text ?? string.Empty, severity, durationSeconds);
        ctx.Root?.InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Smoothly dismisses the active toast matching <paramref name="id"/>.
    /// </summary>
    /// <param name="id">Unique identifier of the <see cref="MacToastItem"/> to dismiss.</param>
    /// <returns><see langword="true"/> if a matching toast was found and dismissal started; otherwise <see langword="false"/>.</returns>
    public static bool Dismiss(string id)
    {
        if (string.IsNullOrEmpty(id))
            return false;

        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        if (ctx.ToastManager == null)
            return false;

        bool dismissed = ctx.ToastManager.Dismiss(id);
        if (dismissed)
            ctx.Root?.InvalidateVisual();
        return dismissed;
    }

    /// <summary>
    /// Immediately clears all active and dismissing toasts from the registered <see cref="MacToastManager"/>.
    /// </summary>
    /// <returns><see langword="true"/> if a toast host is registered and was cleared; otherwise <see langword="false"/>.</returns>
    public static bool Clear()
    {
        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        if (ctx.ToastManager == null)
            return false;

        ctx.ToastManager.Clear();
        ctx.Root?.InvalidateVisual();
        return true;
    }
}

/// <summary>
/// AntdUI-style one-line static facade for top-right macOS Notification Center banners (<see cref="MacNotificationCenter"/>).
/// Degrades safely to a no-op returning <see langword="false"/> when no window context is registered.
/// </summary>
public static class MacNotification
{
    /// <summary>
    /// Displays a Notification Center banner card with the specified severity, lifetime, and optional action button.
    /// </summary>
    /// <param name="title">Bold notification title text.</param>
    /// <param name="message">Notification body message text.</param>
    /// <param name="severity">Semantic severity controlling the badge styling.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>4.5</c>).</param>
    /// <param name="actionText">Optional label for an interactive action button shown on the banner.</param>
    /// <param name="onAction">Optional callback invoked when the banner action button is clicked.</param>
    /// <returns><see langword="true"/> if a notification host is registered and the banner was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Show(
        string title,
        string message,
        MacAlertSeverity severity = MacAlertSeverity.Info,
        double durationSeconds = 4.5,
        string? actionText = null,
        Action? onAction = null)
    {
        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        if (ctx.NotificationCenter == null)
            return false;

        string appName = ctx.Root != null && !string.IsNullOrWhiteSpace(ctx.Root.TitleBar.Title)
            ? ctx.Root.TitleBar.Title
            : "MacUI.Sharp";

        var item = new MacNotificationItem(
            title: title ?? string.Empty,
            message: message ?? string.Empty,
            severity: severity,
            appName: appName,
            timestampText: MacLocalization.Current.Pick("刚刚", "now"),
            actionText: actionText,
            onAction: onAction,
            durationSeconds: durationSeconds);

        ctx.NotificationCenter.Show(item);
        ctx.Root?.InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Displays a success Notification Center banner with <see cref="MacAlertSeverity.Success"/> styling.
    /// </summary>
    /// <param name="title">Bold notification title text.</param>
    /// <param name="message">Notification body message text.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>4.5</c>).</param>
    /// <param name="actionText">Optional label for an interactive action button.</param>
    /// <param name="onAction">Optional callback invoked when the action button is clicked.</param>
    /// <returns><see langword="true"/> if a notification host is registered and the banner was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Success(
        string title,
        string message,
        double durationSeconds = 4.5,
        string? actionText = null,
        Action? onAction = null) =>
        Show(title, message, MacAlertSeverity.Success, durationSeconds, actionText, onAction);

    /// <summary>
    /// Displays an informational Notification Center banner with <see cref="MacAlertSeverity.Info"/> styling.
    /// </summary>
    /// <param name="title">Bold notification title text.</param>
    /// <param name="message">Notification body message text.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>4.5</c>).</param>
    /// <param name="actionText">Optional label for an interactive action button.</param>
    /// <param name="onAction">Optional callback invoked when the action button is clicked.</param>
    /// <returns><see langword="true"/> if a notification host is registered and the banner was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Info(
        string title,
        string message,
        double durationSeconds = 4.5,
        string? actionText = null,
        Action? onAction = null) =>
        Show(title, message, MacAlertSeverity.Info, durationSeconds, actionText, onAction);

    /// <summary>
    /// Displays a warning Notification Center banner with <see cref="MacAlertSeverity.Warning"/> styling.
    /// </summary>
    /// <param name="title">Bold notification title text.</param>
    /// <param name="message">Notification body message text.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>5.0</c>).</param>
    /// <param name="actionText">Optional label for an interactive action button.</param>
    /// <param name="onAction">Optional callback invoked when the action button is clicked.</param>
    /// <returns><see langword="true"/> if a notification host is registered and the banner was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Warning(
        string title,
        string message,
        double durationSeconds = 5.0,
        string? actionText = null,
        Action? onAction = null) =>
        Show(title, message, MacAlertSeverity.Warning, durationSeconds, actionText, onAction);

    /// <summary>
    /// Displays an error Notification Center banner with <see cref="MacAlertSeverity.Error"/> styling.
    /// </summary>
    /// <param name="title">Bold notification title text.</param>
    /// <param name="message">Notification body message text.</param>
    /// <param name="durationSeconds">Display duration in seconds before auto-dismissal (defaults to <c>5.5</c>).</param>
    /// <param name="actionText">Optional label for an interactive action button.</param>
    /// <param name="onAction">Optional callback invoked when the action button is clicked.</param>
    /// <returns><see langword="true"/> if a notification host is registered and the banner was enqueued; otherwise <see langword="false"/>.</returns>
    public static bool Error(
        string title,
        string message,
        double durationSeconds = 5.5,
        string? actionText = null,
        Action? onAction = null) =>
        Show(title, message, MacAlertSeverity.Error, durationSeconds, actionText, onAction);

    /// <summary>
    /// Smoothly dismisses the active notification banner matching <paramref name="id"/>.
    /// </summary>
    /// <param name="id">Unique identifier of the <see cref="MacNotificationItem"/> to dismiss.</param>
    /// <returns><see langword="true"/> if a matching notification was found and dismissal started; otherwise <see langword="false"/>.</returns>
    public static bool Dismiss(string id)
    {
        if (string.IsNullOrEmpty(id))
            return false;

        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        if (ctx.NotificationCenter == null)
            return false;

        bool dismissed = ctx.NotificationCenter.Dismiss(id);
        if (dismissed)
            ctx.Root?.InvalidateVisual();
        return dismissed;
    }

    /// <summary>
    /// Immediately clears all active and dismissing notifications from the registered <see cref="MacNotificationCenter"/>.
    /// </summary>
    /// <returns><see langword="true"/> if a notification host is registered and was cleared; otherwise <see langword="false"/>.</returns>
    public static bool Clear()
    {
        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        if (ctx.NotificationCenter == null)
            return false;

        ctx.NotificationCenter.Clear();
        ctx.Root?.InvalidateVisual();
        return true;
    }
}

/// <summary>
/// AntdUI-style one-line static facade for macOS modal alert dialogs (<see cref="MacAlertDialog"/>)
/// and top-attached sheets (<see cref="MacSheet"/>).
/// Degrades safely to a no-op returning <see langword="false"/> when no window context is registered.
/// </summary>
public static class MacModal
{
    /// <summary>
    /// Shows an informational modal alert dialog with a single confirmation button.
    /// </summary>
    /// <param name="title">Alert dialog title text.</param>
    /// <param name="message">Informative body text displayed beneath the title.</param>
    /// <param name="okText">Optional primary button label; defaults to the localized <c>"OK"</c> string when <see langword="null"/>.</param>
    /// <param name="onOk">Optional callback invoked when the primary button is clicked.</param>
    /// <returns><see langword="true"/> if an active <see cref="MacWindowRoot"/> is registered and the alert was shown; otherwise <see langword="false"/>.</returns>
    public static bool Info(
        string title,
        string message,
        string? okText = null,
        Action? onOk = null)
    {
        MacWindowRoot? root = MacUIContext.Root;
        if (root == null)
            return false;

        string primaryLabel = okText ?? MacLocalization.Current.Get("common.ok", "OK");
        var dialog = new MacAlertDialog(
            title: title,
            message: message ?? string.Empty,
            primaryButtonText: primaryLabel,
            icon: MacIconGlyph.Info);

        if (onOk != null)
            dialog.PrimaryClicked += onOk;

        root.ShowOverlay(dialog);
        BindDynamicIconTint(root, dialog, static theme => MacSystemColors.SystemBlue.Resolve(theme.IsDark));
        return true;
    }

    /// <summary>
    /// Shows a warning modal alert dialog with a single acknowledgment button.
    /// </summary>
    /// <param name="title">Alert dialog title text.</param>
    /// <param name="message">Warning body text displayed beneath the title.</param>
    /// <param name="okText">Optional primary button label; defaults to the localized <c>"OK"</c> string when <see langword="null"/>.</param>
    /// <param name="onOk">Optional callback invoked when the primary button is clicked.</param>
    /// <returns><see langword="true"/> if an active <see cref="MacWindowRoot"/> is registered and the alert was shown; otherwise <see langword="false"/>.</returns>
    public static bool Warning(
        string title,
        string message,
        string? okText = null,
        Action? onOk = null)
    {
        MacWindowRoot? root = MacUIContext.Root;
        if (root == null)
            return false;

        string primaryLabel = okText ?? MacLocalization.Current.Get("common.ok", "OK");
        var dialog = new MacAlertDialog(
            title: title,
            message: message ?? string.Empty,
            primaryButtonText: primaryLabel,
            icon: MacIconGlyph.Warning);

        if (onOk != null)
            dialog.PrimaryClicked += onOk;

        root.ShowOverlay(dialog);
        BindDynamicIconTint(root, dialog, static theme => MacSystemColors.SystemOrange.Resolve(theme.IsDark));
        return true;
    }

    /// <summary>
    /// Shows a two-button confirmation modal alert dialog with confirm and cancel actions.
    /// </summary>
    /// <param name="title">Alert dialog title text.</param>
    /// <param name="message">Confirmation body text displayed beneath the title.</param>
    /// <param name="onConfirm">Optional callback invoked when the primary confirmation button is clicked.</param>
    /// <param name="onCancel">Optional callback invoked when the secondary cancel button is clicked.</param>
    /// <param name="confirmText">Optional confirm button label; defaults to the localized <c>"OK"</c> string when <see langword="null"/>.</param>
    /// <param name="cancelText">Optional cancel button label; defaults to the localized <c>"Cancel"</c> string when <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if an active <see cref="MacWindowRoot"/> is registered and the dialog was shown; otherwise <see langword="false"/>.</returns>
    public static bool Confirm(
        string title,
        string message,
        Action? onConfirm = null,
        Action? onCancel = null,
        string? confirmText = null,
        string? cancelText = null)
    {
        MacWindowRoot? root = MacUIContext.Root;
        if (root == null)
            return false;

        string primaryLabel = confirmText ?? MacLocalization.Current.Get("common.ok", "OK");
        string secondaryLabel = cancelText ?? MacLocalization.Current.Get("common.cancel", "Cancel");

        var dialog = new MacAlertDialog(
            title: title,
            message: message ?? string.Empty,
            primaryButtonText: primaryLabel,
            secondaryButtonText: secondaryLabel,
            icon: MacIconGlyph.Info)
        {
            StackedButtons = false
        };

        if (onConfirm != null)
            dialog.PrimaryClicked += onConfirm;
        if (onCancel != null)
            dialog.SecondaryClicked += onCancel;

        root.ShowOverlay(dialog);
        BindDynamicIconTint(root, dialog, static theme => theme.AccentColor);
        return true;
    }

    /// <summary>
    /// Shows a two-button destructive confirmation modal alert dialog with a red danger action and cancel button.
    /// </summary>
    /// <param name="title">Alert dialog title text.</param>
    /// <param name="message">Warning body text describing the irreversible action.</param>
    /// <param name="onConfirm">Optional callback invoked when the destructive action button is clicked.</param>
    /// <param name="onCancel">Optional callback invoked when the cancel button is clicked.</param>
    /// <param name="destructiveText">Optional destructive button label; defaults to the localized <c>"Delete"</c> string when <see langword="null"/>.</param>
    /// <param name="cancelText">Optional cancel button label; defaults to the localized <c>"Cancel"</c> string when <see langword="null"/>.</param>
    /// <returns><see langword="true"/> if an active <see cref="MacWindowRoot"/> is registered and the dialog was shown; otherwise <see langword="false"/>.</returns>
    public static bool Destructive(
        string title,
        string message,
        Action? onConfirm = null,
        Action? onCancel = null,
        string? destructiveText = null,
        string? cancelText = null)
    {
        MacWindowRoot? root = MacUIContext.Root;
        if (root == null)
            return false;

        string dangerLabel = destructiveText ?? MacLocalization.Current.Pick("删除", "Delete");
        string secondaryLabel = cancelText ?? MacLocalization.Current.Get("common.cancel", "Cancel");

        var dialog = new MacAlertDialog(
            title: title,
            message: message ?? string.Empty,
            primaryButtonText: string.Empty,
            secondaryButtonText: secondaryLabel,
            destructiveButtonText: dangerLabel,
            icon: MacIconGlyph.Warning)
        {
            StackedButtons = false
        };

        if (onConfirm != null)
            dialog.DestructiveClicked += onConfirm;
        if (onCancel != null)
            dialog.SecondaryClicked += onCancel;

        root.ShowOverlay(dialog);
        BindDynamicIconTint(root, dialog, static theme => MacSystemColors.SystemRed.Resolve(theme.IsDark));
        return true;
    }

    private static void BindDynamicIconTint(
        MacWindowRoot root,
        MacAlertDialog dialog,
        Func<MacTheme, MacColor> resolveTint)
    {
        MacColor lastAutoTint = resolveTint(dialog.EffectiveTheme);
        dialog.IconTint = lastAutoTint;

        if (!dialog.IsAttachedToVisualTree)
            return;

        Action<MacTheme>? onThemeChanged = null;
        Action? onDetached = null;

        void Detach()
        {
            if (onThemeChanged != null)
                root.ThemeChanged -= onThemeChanged;
            if (onDetached != null)
                dialog.DetachedFromVisualTree -= onDetached;
        }

        onThemeChanged = _ =>
        {
            if (!dialog.IsAttachedToVisualTree)
            {
                Detach();
                return;
            }

            if (dialog.IconTint != lastAutoTint)
            {
                Detach();
                return;
            }

            lastAutoTint = resolveTint(dialog.EffectiveTheme);
            dialog.IconTint = lastAutoTint;
        };

        onDetached = Detach;

        root.ThemeChanged += onThemeChanged;
        dialog.DetachedFromVisualTree += onDetached;
    }

    /// <summary>
    /// Shows a top-attached modal <see cref="MacSheet"/> hosting custom <paramref name="content"/> and standard footer buttons.
    /// </summary>
    /// <param name="title">Sheet header title text.</param>
    /// <param name="content">Custom UI element displayed inside the sheet body.</param>
    /// <param name="subtitle">Optional secondary subtitle displayed beneath the header title.</param>
    /// <param name="onConfirm">Optional callback invoked when the confirm button is clicked (at most once per presentation).</param>
    /// <param name="onCancel">Optional callback invoked when cancelled or dismissed via Escape/close (at most once per presentation).</param>
    /// <param name="confirmText">Optional confirm button label; when specified or when <paramref name="onConfirm"/> is non-null, renders both Cancel and Confirm buttons.</param>
    /// <param name="cancelText">Optional cancel/done button label; defaults to localized <c>"Cancel"</c> or <c>"Done"</c>.</param>
    /// <returns><see langword="true"/> if an active <see cref="MacWindowRoot"/> is registered and the sheet was shown; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is <see langword="null"/>.</exception>
    public static bool ShowSheet(
        string title,
        MacElement content,
        string? subtitle = null,
        Action? onConfirm = null,
        Action? onCancel = null,
        string? confirmText = null,
        string? cancelText = null)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        MacWindowRoot? root = MacUIContext.Root;
        if (root == null)
            return false;

        var sheet = new MacSheet(title, subtitle)
        {
            Content = content
        };

        var footerGrid = new MacGrid
        {
            ColumnSpacing = 8f
        };
        footerGrid.Rows.Add(MacGridLength.Auto);
        footerGrid.Columns.Add(MacGridLength.Star(1f));

        bool resolved = false;
        void ResolveConfirm()
        {
            if (resolved)
                return;
            resolved = true;
            onConfirm?.Invoke();
        }

        void ResolveCancel()
        {
            if (resolved)
                return;
            resolved = true;
            onCancel?.Invoke();
        }

        bool hasConfirmAction = onConfirm != null || !string.IsNullOrWhiteSpace(confirmText);
        if (hasConfirmAction)
        {
            footerGrid.Columns.Add(MacGridLength.Auto);
            footerGrid.Columns.Add(MacGridLength.Auto);

            var cancelBtn = new MacPushButton(
                cancelText ?? MacLocalization.Current.Get("common.cancel", "Cancel"),
                MacButtonVariant.Secondary);
            cancelBtn.Clicked += () =>
            {
                ResolveCancel();
                sheet.RequestDismiss();
            };

            var confirmBtn = new MacPushButton(
                confirmText ?? MacLocalization.Current.Get("common.ok", "OK"),
                MacButtonVariant.Primary);
            confirmBtn.Clicked += () =>
            {
                ResolveConfirm();
                sheet.RequestDismiss();
            };

            footerGrid.Add(cancelBtn, row: 0, col: 1);
            footerGrid.Add(confirmBtn, row: 0, col: 2);
        }
        else
        {
            footerGrid.Columns.Add(MacGridLength.Auto);

            var doneBtn = new MacPushButton(
                cancelText ?? MacLocalization.Current.Get("common.done", "Done"),
                MacButtonVariant.Primary);
            doneBtn.Clicked += () =>
            {
                ResolveCancel();
                sheet.RequestDismiss();
            };

            footerGrid.Add(doneBtn, row: 0, col: 1);
        }

        sheet.Footer = footerGrid;
        root.ShowOverlay(sheet);
        sheet.DismissRequested += ResolveCancel;
        return true;
    }

    /// <summary>
    /// Dismisses the currently active modal alert or sheet overlay on the registered <see cref="MacWindowRoot"/>.
    /// </summary>
    /// <returns><see langword="true"/> if an active overlay was present and dismissed; otherwise <see langword="false"/>.</returns>
    public static bool Dismiss()
    {
        MacWindowRoot? root = MacUIContext.Root;
        if (root == null || root.ActiveOverlay == null)
            return false;

        root.DismissOverlay();
        return true;
    }
}

/// <summary>
/// AntdUI-style static facade for opening and closing the window-level sliding <see cref="MacDrawer"/>.
/// Degrades safely to a no-op returning <see langword="false"/> when no drawer host is registered.
/// </summary>
public static class MacDrawerHost
{
    /// <summary>
    /// Gets a value indicating whether the active window's <see cref="MacDrawer"/> is currently open.
    /// </summary>
    public static bool IsOpen => MacUIContext.Drawer?.IsOpen ?? false;

    /// <summary>
    /// Configures and opens the active window's sliding <see cref="MacDrawer"/> with the specified content, edge placement, and size.
    /// </summary>
    /// <param name="title">Drawer header title text.</param>
    /// <param name="content">Primary UI element displayed inside the drawer's scrollable body.</param>
    /// <param name="subtitle">Optional subtitle displayed beneath the drawer header title.</param>
    /// <param name="placement">Viewport edge from which the drawer slides in (defaults to <see cref="MacDrawerPlacement.Right"/>).</param>
    /// <param name="size">Drawer width (for Left/Right) or height (for Top/Bottom) in DIPs (defaults to <c>360f</c>; non-finite values fall back to <c>360f</c>).</param>
    /// <param name="footer">Optional fixed footer element pinned at the bottom of the drawer.</param>
    /// <returns><see langword="true"/> if a drawer host is registered and opened or updated; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="content"/> is <see langword="null"/>.</exception>
    public static bool Open(
        string title,
        MacElement content,
        string? subtitle = null,
        MacDrawerPlacement placement = MacDrawerPlacement.Right,
        float size = 360f,
        MacElement? footer = null)
    {
        if (content == null)
            throw new ArgumentNullException(nameof(content));

        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        MacDrawer? drawer = ctx.Drawer;
        if (drawer == null)
            return false;

        float safeSize = float.IsNaN(size) || float.IsInfinity(size) ? 360f : size;
        drawer.Title = title;
        drawer.Subtitle = subtitle;
        drawer.Placement = placement;
        drawer.DrawerSize = safeSize;
        drawer.Content = content;
        drawer.Footer = footer;

        bool wasOpen = drawer.IsOpen;
        MacWindowRoot? root = ctx.Root;
        Action? restoreFocus = null;
        if (!wasOpen && root != null)
        {
            root.FocusManager.SaveFocus();
            restoreFocus = AttachDrawerFocusRestore(root, drawer);
        }

        if (!wasOpen)
        {
            try
            {
                drawer.Open();
            }
            catch
            {
                restoreFocus?.Invoke();
                throw;
            }

            if (!drawer.IsOpen)
            {
                restoreFocus?.Invoke();
                root?.InvalidateMeasure();
                root?.InvalidateVisual();
                return true;
            }
        }
        else
        {
            drawer.InvalidateMeasure();
            drawer.InvalidateVisual();
        }

        root?.FocusManager.SetFocus(drawer);
        root?.InvalidateMeasure();
        root?.InvalidateVisual();
        return true;
    }

    /// <summary>
    /// Closes the active window's sliding <see cref="MacDrawer"/> if it is currently open and restores previous keyboard focus.
    /// </summary>
    /// <returns><see langword="true"/> if an open drawer was closed; otherwise <see langword="false"/>.</returns>
    public static bool Close()
    {
        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        MacDrawer? drawer = ctx.Drawer;
        if (drawer == null || !drawer.IsOpen)
            return false;

        drawer.Close();

        // If focus was saved by MacDrawerHost.Open, OpenChanged(false) above already restored it.
        // Fallback: if the drawer was opened directly outside MacDrawerHost and still holds focus, clear it.
        if (ctx.Root != null && IsElementOrDescendant(ctx.Root.FocusManager.FocusedElement, drawer))
            ctx.Root.FocusManager.ClearFocus();

        ctx.Root?.InvalidateVisual();
        return true;
    }

    private static Action AttachDrawerFocusRestore(MacWindowRoot root, MacDrawer drawer)
    {
        int restoredFlag = 0;
        Action<bool>? onOpenChanged = null;
        Action? onDetached = null;

        void RestoreOnce()
        {
            if (Interlocked.Exchange(ref restoredFlag, 1) != 0)
                return;

            if (onOpenChanged != null)
                drawer.OpenChanged -= onOpenChanged;
            if (onDetached != null)
                drawer.DetachedFromVisualTree -= onDetached;

            if (!root.FocusManager.RestoreSavedFocus(root))
            {
                if (IsElementOrDescendant(root.FocusManager.FocusedElement, drawer))
                    root.FocusManager.ClearFocus();
                else
                    root.FocusManager.ValidateFocus(root);
            }
            else
            {
                root.FocusManager.ValidateFocus(root);
            }
        }

        onOpenChanged = isOpen =>
        {
            if (!isOpen)
                RestoreOnce();
        };

        onDetached = RestoreOnce;

        drawer.OpenChanged += onOpenChanged;
        drawer.DetachedFromVisualTree += onDetached;
        return RestoreOnce;
    }

    private static bool IsElementOrDescendant(MacElement? candidate, MacElement ancestor)
    {
        MacElement? current = candidate;
        while (current != null)
        {
            if (ReferenceEquals(current, ancestor))
                return true;
            current = current.Parent;
        }

        return false;
    }
}
