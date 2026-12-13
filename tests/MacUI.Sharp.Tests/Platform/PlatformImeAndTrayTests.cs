using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.Platform;

public sealed class PlatformImeAndTrayTests
{
    private sealed class RecordingTrayBackend : IMacTrayIconBackend
    {
        public bool IsSupported => true;
        public bool IsVisible { get; private set; }
        public string LastTooltip { get; private set; } = string.Empty;
        public int ShowCalls { get; private set; }
        public int TooltipUpdateCalls { get; private set; }
        public int MenuUpdateCalls { get; private set; }
        public int HideCalls { get; private set; }
        public int DisposeCalls { get; private set; }
        public IReadOnlyList<MacTrayMenuItem> LastMenu { get; private set; } = Array.Empty<MacTrayMenuItem>();
        public List<(string Title, string Message)> Notifications { get; } = new();

        public event Action? Clicked;
        public event Action? DoubleClicked;

        public void Show(string tooltip, IReadOnlyList<MacTrayMenuItem> menuItems)
        {
            ShowCalls++;
            IsVisible = true;
            LastTooltip = tooltip;
            LastMenu = new List<MacTrayMenuItem>(menuItems);
        }

        public void UpdateTooltip(string tooltip)
        {
            TooltipUpdateCalls++;
            LastTooltip = tooltip;
        }

        public void UpdateMenu(IReadOnlyList<MacTrayMenuItem> menuItems)
        {
            MenuUpdateCalls++;
            LastMenu = new List<MacTrayMenuItem>(menuItems);
        }

        public void ShowNotification(string title, string message)
        {
            Notifications.Add((title, message));
        }

        public void Hide()
        {
            HideCalls++;
            IsVisible = false;
        }

        public void Dispose()
        {
            DisposeCalls++;
            IsVisible = false;
        }

        public void SimulateClick() => Clicked?.Invoke();
        public void SimulateDoubleClick() => DoubleClicked?.Invoke();
    }

    // -------------------------------------------------------------------------
    // 1. On-Demand Rendering Platform Options
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPlatformOptions_RenderOnDemand_DefaultsToTrueAndCanToggle()
    {
        var options = new MacPlatformOptions();
        Assert.True(options.RenderOnDemand);

        options.RenderOnDemand = false;
        Assert.False(options.RenderOnDemand);

        options.RenderOnDemand = true;
        Assert.True(options.RenderOnDemand);
    }

    // -------------------------------------------------------------------------
    // 2. Win32 IME DIP-to-Physical Caret Rect Conversion
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(1.0f, 100, 200, 102, 220)]
    [InlineData(1.5f, 150, 300, 153, 330)]
    [InlineData(2.0f, 200, 400, 204, 440)]
    public void Win32ImeHelper_ComputePhysicalCaretRect_ScalesAcrossDpiLevels(
        float dpiScale,
        int expectedLeft,
        int expectedTop,
        int expectedRight,
        int expectedBottom)
    {
        var dipRect = new MacRect(100f, 200f, 2f, 20f);
        Win32Native.RECT physical = Win32ImeHelper.ComputePhysicalCaretRect(dipRect, dpiScale);

        Assert.Equal(expectedLeft, physical.Left);
        Assert.Equal(expectedTop, physical.Top);
        Assert.Equal(expectedRight, physical.Right);
        Assert.Equal(expectedBottom, physical.Bottom);
        Assert.Equal(expectedRight - expectedLeft, physical.Width);
        Assert.Equal(expectedBottom - expectedTop, physical.Height);
    }

    [Fact]
    public void Win32ImeHelper_ComputePhysicalCaretRect_ClampsInvalidInputsSafely()
    {
        Win32Native.RECT fromNegative = Win32ImeHelper.ComputePhysicalCaretRect(new MacRect(-25f, -10f, 0f, 0f), 1.5f);
        Assert.Equal(0, fromNegative.Left);
        Assert.Equal(0, fromNegative.Top);
        Assert.Equal(1, fromNegative.Width);
        Assert.Equal(1, fromNegative.Height);

        Win32Native.RECT fromInvalidScale = Win32ImeHelper.ComputePhysicalCaretRect(new MacRect(40f, 50f, 2f, 18f), 0f);
        Assert.Equal(40, fromInvalidScale.Left);
        Assert.Equal(50, fromInvalidScale.Top);
        Assert.Equal(2, fromInvalidScale.Width);
        Assert.Equal(18, fromInvalidScale.Height);

        Win32Native.RECT fromNaNScale = Win32ImeHelper.ComputePhysicalCaretRect(new MacRect(12f, 24f, 4f, 16f), float.NaN);
        Assert.Equal(12, fromNaNScale.Left);
        Assert.Equal(24, fromNaNScale.Top);
        Assert.Equal(4, fromNaNScale.Width);
        Assert.Equal(16, fromNaNScale.Height);
    }

    [Fact]
    public void MacImeCompositionEventArgs_NormalizesNullAndNegativeCursor()
    {
        var args = new MacImeCompositionEventArgs(null!, cursorIndex: -5, isActive: true, isCommitted: false);
        Assert.Equal(string.Empty, args.CompositionText);
        Assert.Equal(0, args.CursorIndex);
        Assert.True(args.IsActive);
        Assert.False(args.IsCommitted);
    }

    // -------------------------------------------------------------------------
    // 3. Extended Virtual Key & X11 KeySym Mapping (F1..F12 + Punctuation)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(0x70, MacKey.F1)]
    [InlineData(0x71, MacKey.F2)]
    [InlineData(0x72, MacKey.F3)]
    [InlineData(0x73, MacKey.F4)]
    [InlineData(0x74, MacKey.F5)]
    [InlineData(0x75, MacKey.F6)]
    [InlineData(0x76, MacKey.F7)]
    [InlineData(0x77, MacKey.F8)]
    [InlineData(0x78, MacKey.F9)]
    [InlineData(0x79, MacKey.F10)]
    [InlineData(0x7A, MacKey.F11)]
    [InlineData(0x7B, MacKey.F12)]
    public void Win32Native_MapVirtualKey_MapsFunctionKeysF1ThroughF12(int vk, MacKey expected)
    {
        Assert.Equal(expected, Win32Native.MapVirtualKey(vk));
    }

    [Theory]
    [InlineData(0xBD, MacKey.Minus)]
    [InlineData(0xBB, MacKey.Equal)]
    [InlineData(0xDB, MacKey.LeftBracket)]
    [InlineData(0xDD, MacKey.RightBracket)]
    [InlineData(0xDC, MacKey.Backslash)]
    [InlineData(0xBA, MacKey.Semicolon)]
    [InlineData(0xDE, MacKey.Quote)]
    [InlineData(0xBC, MacKey.Comma)]
    [InlineData(0xBE, MacKey.Period)]
    [InlineData(0xBF, MacKey.Slash)]
    [InlineData(0xC0, MacKey.Grave)]
    public void Win32Native_MapVirtualKey_MapsOemPunctuationKeys(int vk, MacKey expected)
    {
        Assert.Equal(expected, Win32Native.MapVirtualKey(vk));
    }

    [Theory]
    [InlineData(0xFFBEUL, MacKey.F1)]
    [InlineData(0xFFC3UL, MacKey.F6)]
    [InlineData(0xFFC9UL, MacKey.F12)]
    [InlineData(0x002DUL, MacKey.Minus)]
    [InlineData(0x003DUL, MacKey.Equal)]
    [InlineData(0x005BUL, MacKey.LeftBracket)]
    [InlineData(0x005DUL, MacKey.RightBracket)]
    [InlineData(0x005CUL, MacKey.Backslash)]
    [InlineData(0x003BUL, MacKey.Semicolon)]
    [InlineData(0x0027UL, MacKey.Quote)]
    [InlineData(0x002CUL, MacKey.Comma)]
    [InlineData(0x002EUL, MacKey.Period)]
    [InlineData(0x002FUL, MacKey.Slash)]
    [InlineData(0x0060UL, MacKey.Grave)]
    public void X11Native_MapKeySym_MapsFunctionKeysAndPunctuationKeys(ulong keySym, MacKey expected)
    {
        Assert.Equal(expected, X11Native.MapKeySym(keySym));
    }

    // -------------------------------------------------------------------------
    // 4. System Tray Controller, Backends & Headless Fallback
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTrayIcon_MenuManagement_TooltipUpdates_AndTriggerMenuItem()
    {
        var backend = new RecordingTrayBackend();
        using var tray = new MacTrayIcon(customBackend: backend);

        int openClicks = 0;
        int disabledClicks = 0;

        tray.Tooltip = "MacUI Agent";
        tray.AddMenuItem("Open Window", () => openClicks++)
            .AddSeparator()
            .AddMenuItem("Disabled Action", () => disabledClicks++, isEnabled: false)
            .AddMenuItem("Checked Mode", null, isEnabled: true, isChecked: true);

        Assert.Equal(4, tray.MenuItems.Count);
        Assert.True(tray.MenuItems[1].IsSeparator);
        Assert.False(tray.MenuItems[2].IsEnabled);
        Assert.True(tray.MenuItems[3].IsChecked);
        Assert.Equal(0, backend.TooltipUpdateCalls);
        Assert.Equal(0, backend.MenuUpdateCalls);

        tray.Show();
        Assert.True(tray.IsVisible);
        Assert.True(tray.IsNativeSupported);
        Assert.Equal(1, backend.ShowCalls);
        Assert.Equal("MacUI Agent", backend.LastTooltip);
        Assert.Equal(4, backend.LastMenu.Count);

        // Updating tooltip while visible forwards immediately; assigning identical string is a no-op.
        tray.Tooltip = "MacUI Agent - Running";
        tray.Tooltip = "MacUI Agent - Running";
        Assert.Equal(1, backend.TooltipUpdateCalls);
        Assert.Equal("MacUI Agent - Running", backend.LastTooltip);

        // TriggerMenuItem respects enabled state, separators, and bounds.
        Assert.True(tray.TriggerMenuItem(0));
        Assert.Equal(1, openClicks);
        Assert.False(tray.TriggerMenuItem(1)); // separator
        Assert.False(tray.TriggerMenuItem(2)); // disabled
        Assert.Equal(0, disabledClicks);
        Assert.True(tray.TriggerMenuItem(3));  // enabled with null callback
        Assert.False(tray.TriggerMenuItem(-1));
        Assert.False(tray.TriggerMenuItem(99));

        // Clearing menu items syncs while visible.
        tray.ClearMenuItems();
        Assert.Empty(tray.MenuItems);
        Assert.Equal(1, backend.MenuUpdateCalls);
        Assert.Empty(backend.LastMenu);

        tray.Hide();
        Assert.False(tray.IsVisible);
        Assert.Equal(1, backend.HideCalls);
    }

    [Fact]
    public void MacTrayIcon_NotificationsAndClickEvents_ForwardCleanly()
    {
        var backend = new RecordingTrayBackend();
        using var tray = new MacTrayIcon(customBackend: backend);

        int clickCount = 0;
        int doubleClickCount = 0;
        string? receivedTitle = null;
        string? receivedMessage = null;

        tray.Clicked += () => clickCount++;
        tray.DoubleClicked += () => doubleClickCount++;
        tray.NotificationSent += (title, message) =>
        {
            receivedTitle = title;
            receivedMessage = message;
        };

        tray.Show();
        backend.SimulateClick();
        backend.SimulateDoubleClick();

        Assert.Equal(1, clickCount);
        Assert.Equal(1, doubleClickCount);

        tray.ShowNotification("Build Complete", "MacUI.Sharp succeeded.");
        Assert.Equal("Build Complete", receivedTitle);
        Assert.Equal("MacUI.Sharp succeeded.", receivedMessage);
        Assert.Single(backend.Notifications);
        Assert.Equal(("Build Complete", "MacUI.Sharp succeeded."), backend.Notifications[0]);
    }

    [Fact]
    public void MacTrayIcon_HeadlessFallback_WorksSafelyWithoutNativeBackend()
    {
        Func<IntPtr, IMacTrayIconBackend?>? previousFactory = MacTrayIcon.PlatformBackendFactory;
        try
        {
            MacTrayIcon.PlatformBackendFactory = null;
            using var tray = new MacTrayIcon();

            Assert.False(tray.IsNativeSupported);
            Assert.False(tray.IsVisible);

            int notified = 0;
            tray.NotificationSent += (_, _) => notified++;

            tray.Tooltip = "Headless Tray";
            tray.AddMenuItem("Quit");
            tray.Show();
            Assert.True(tray.IsVisible);

            tray.ShowNotification("Notice", "Running in headless mode.");
            Assert.Equal(1, notified);

            tray.Hide();
            Assert.False(tray.IsVisible);
        }
        finally
        {
            MacTrayIcon.PlatformBackendFactory = previousFactory;
        }
    }

    [Fact]
    public void MacTrayIcon_Dispose_IsIdempotentAndSafelyGuardsSubsequentCalls()
    {
        var backend = new RecordingTrayBackend();
        var tray = new MacTrayIcon(customBackend: backend);
        tray.AddMenuItem("Ping", () => { });
        tray.Show();

        tray.Dispose();
        tray.Dispose();

        Assert.Equal(1, backend.DisposeCalls);
        Assert.False(tray.IsVisible);
        Assert.False(tray.TriggerMenuItem(0));

        int notificationsAfterDispose = 0;
        tray.NotificationSent += (_, _) => notificationsAfterDispose++;
        tray.ShowNotification("Ignored", "Already disposed");
        Assert.Equal(0, notificationsAfterDispose);
        Assert.Empty(backend.Notifications);

        Assert.Throws<ObjectDisposedException>(() => tray.Show());
    }

    [Fact]
    public void LinuxTrayIcon_HeadlessLifecycle_OperatesSafelyWithoutThrowing()
    {
        using var linuxTray = new LinuxTrayIcon();
        var items = new[] { new MacTrayMenuItem("Status"), MacTrayMenuItem.Separator() };

        linuxTray.Show("Linux Tray", items);
        Assert.True(linuxTray.IsVisible);
        Assert.Equal("Linux Tray", linuxTray.Tooltip);
        Assert.Equal(2, linuxTray.MenuItems.Count);

        linuxTray.UpdateTooltip("Updated Tooltip");
        Assert.Equal("Updated Tooltip", linuxTray.Tooltip);

        linuxTray.UpdateMenu(Array.Empty<MacTrayMenuItem>());
        Assert.Empty(linuxTray.MenuItems);

        linuxTray.Hide();
        Assert.False(linuxTray.IsVisible);

        linuxTray.Dispose();
        linuxTray.Dispose();
        Assert.False(linuxTray.IsVisible);
    }
}
