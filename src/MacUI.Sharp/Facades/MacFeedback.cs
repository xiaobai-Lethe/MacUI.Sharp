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

    public MacDrawer Drawer { get; }

    public MacNotificationCenter NotificationCenter { get; }

    public MacToastManager ToastManager { get; }

    protected override bool CanCullSubtreeByBounds => false;

    public override bool HasActiveAnimation =>
        ToastManager.HasActiveAnimation ||
        NotificationCenter.HasActiveAnimation ||
        Drawer.HasActiveAnimation;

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

    public static MacWindowRoot? Root
    {
        get
        {
            lock (Sync)
                return _current.Root;
        }
    }

    public static MacToastManager? ToastManager
    {
        get
        {
            lock (Sync)
                return _current.ToastManager;
        }
    }

    public static MacNotificationCenter? NotificationCenter
    {
        get
        {
            lock (Sync)
                return _current.NotificationCenter;
        }
    }

    public static MacDrawer? Drawer
    {
        get
        {
            lock (Sync)
                return _current.Drawer;
        }
    }

    public static IPlatformWindow? Window
    {
        get
        {
            lock (Sync)
                return _current.Window;
        }
    }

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
    public static bool Success(string text, double durationSeconds = 3.0) =>
        Show(text, MacAlertSeverity.Success, durationSeconds);

    public static bool Info(string text, double durationSeconds = 3.0) =>
        Show(text, MacAlertSeverity.Info, durationSeconds);

    public static bool Warning(string text, double durationSeconds = 3.5) =>
        Show(text, MacAlertSeverity.Warning, durationSeconds);

    public static bool Error(string text, double durationSeconds = 4.0) =>
        Show(text, MacAlertSeverity.Error, durationSeconds);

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

    public static bool Dismiss(string id)
    {
        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        if (ctx.ToastManager == null)
            return false;

        bool dismissed = ctx.ToastManager.Dismiss(id);
        if (dismissed)
            ctx.Root?.InvalidateVisual();
        return dismissed;
    }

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

    public static bool Success(
        string title,
        string message,
        double durationSeconds = 4.5,
        string? actionText = null,
        Action? onAction = null) =>
        Show(title, message, MacAlertSeverity.Success, durationSeconds, actionText, onAction);

    public static bool Info(
        string title,
        string message,
        double durationSeconds = 4.5,
        string? actionText = null,
        Action? onAction = null) =>
        Show(title, message, MacAlertSeverity.Info, durationSeconds, actionText, onAction);

    public static bool Warning(
        string title,
        string message,
        double durationSeconds = 5.0,
        string? actionText = null,
        Action? onAction = null) =>
        Show(title, message, MacAlertSeverity.Warning, durationSeconds, actionText, onAction);

    public static bool Error(
        string title,
        string message,
        double durationSeconds = 5.5,
        string? actionText = null,
        Action? onAction = null) =>
        Show(title, message, MacAlertSeverity.Error, durationSeconds, actionText, onAction);

    public static bool Dismiss(string id)
    {
        MacUIContext.ContextState ctx = MacUIContext.Snapshot();
        if (ctx.NotificationCenter == null)
            return false;

        bool dismissed = ctx.NotificationCenter.Dismiss(id);
        if (dismissed)
            ctx.Root?.InvalidateVisual();
        return dismissed;
    }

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
    public static bool IsOpen => MacUIContext.Drawer?.IsOpen ?? false;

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

        drawer.Title = title;
        drawer.Subtitle = subtitle;
        drawer.Placement = placement;
        drawer.DrawerSize = size;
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
