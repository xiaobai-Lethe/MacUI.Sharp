using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Facades;

[Collection("MacConfigGlobal")]
public sealed class UnifiedFacadesTests : IDisposable
{
    public UnifiedFacadesTests()
    {
        ResetGlobals();
    }

    public void Dispose()
    {
        ResetGlobals();
    }

    private static void ResetGlobals()
    {
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacEventHub.Clear();
        MacUIContext.Clear();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
    }

    [Fact]
    public void MacConfig_SyncsThemeLanguageAndMinimizeEffectAcrossMultipleAttachedWindows()
    {
        var rootA = new MacWindowRoot();
        var rootB = new MacWindowRoot();
        var winA = new FakePlatformWindow();
        var winB = new FakePlatformWindow();

        var observedThemes = new List<MacTheme>();
        var observedEffects = new List<(MacWindowMinimizeEffect Effect, int Duration)>();
        var observedLanguages = new List<string>();

        Action<MacTheme> onTheme = t => observedThemes.Add(t);
        Action<MacWindowMinimizeEffect, int> onEffect = (e, d) => observedEffects.Add((e, d));
        Action<string> onLang = l => observedLanguages.Add(l);

        MacConfig.ThemeChanged += onTheme;
        MacConfig.MinimizeEffectChanged += onEffect;
        MacConfig.LanguageChanged += onLang;

        try
        {
            using IDisposable attachA = MacConfig.AttachWindow(rootA, winA);
            using IDisposable attachB = MacConfig.AttachWindow(rootB, winB);

            Assert.Equal(2, MacConfig.AttachedWindowCount);
            Assert.False(rootA.Theme.IsDark);
            Assert.False(rootB.Theme.IsDark);

            MacConfig.SetDarkMode(true);
            Assert.True(MacConfig.IsDark);
            Assert.Equal(MacThemeMode.Dark, MacConfig.ThemeMode);
            Assert.True(rootA.Theme.IsDark);
            Assert.True(rootB.Theme.IsDark);

            // Duplicate call should not raise redundant ThemeChanged
            int countBeforeDup = observedThemes.Count;
            MacConfig.SetDarkMode(true);
            Assert.Equal(countBeforeDup, observedThemes.Count);

            MacConfig.ToggleLiquidGlass();
            Assert.Equal(MacVisualStyle.LiquidGlass, MacConfig.VisualStyle);
            Assert.True(MacConfig.IsLiquidGlass);
            Assert.True(rootA.Theme.IsLiquidGlass);
            Assert.True(rootB.Theme.IsLiquidGlass);

            MacConfig.SetAccent(MacAccentColor.Purple);
            Assert.Equal(MacAccentColor.Purple, MacConfig.Accent);
            Assert.Equal(MacAccentColor.Purple, rootA.Theme.Accent);
            Assert.Equal(MacAccentColor.Purple, rootB.Theme.Accent);

            MacConfig.SetMinimizeEffect(MacWindowMinimizeEffect.Genie, 420);
            Assert.Equal(MacWindowMinimizeEffect.Genie, MacConfig.MinimizeEffect);
            Assert.Equal(420, MacConfig.MinimizeDurationMs);
            Assert.Equal(MacWindowMinimizeEffect.Genie, winA.MinimizeEffect);
            Assert.Equal(420, winA.MinimizeEffectDurationMs);
            Assert.Equal(MacWindowMinimizeEffect.Genie, winB.MinimizeEffect);
            Assert.Equal(420, winB.MinimizeEffectDurationMs);
            Assert.Single(observedEffects);

            MacConfig.SetTextRenderingMode(MacTextRenderingMode.AntiAliasGridFit);
            Assert.Equal(MacTextRenderingMode.AntiAliasGridFit, MacConfig.TextRenderingMode);
            Assert.Equal(MacTextRenderingMode.AntiAliasGridFit, MacTextMetrics.TextRenderingMode);

            MacConfig.ToggleLanguage();
            Assert.Equal(MacLocalization.ChineseSimplified, MacConfig.Language);
            Assert.Equal(MacLocalization.ChineseSimplified, MacLocalization.Current.CurrentLanguage);
            Assert.Single(observedLanguages);
            Assert.Equal(MacLocalization.ChineseSimplified, observedLanguages[0]);

            // Detaching rootB stops future syncing on rootB while rootA keeps syncing
            attachB.Dispose();
            Assert.Equal(1, MacConfig.AttachedWindowCount);

            MacConfig.ToggleDarkMode();
            Assert.False(rootA.Theme.IsDark);
            Assert.True(rootB.Theme.IsDark);

            MacConfig.ResetDefaults();
            Assert.False(MacConfig.IsDark);
            Assert.Equal(MacVisualStyle.Classic, MacConfig.VisualStyle);
            Assert.Equal(MacAccentColor.Blue, MacConfig.Accent);
            Assert.Equal(MacLocalization.English, MacConfig.Language);
            Assert.Equal(MacWindowMinimizeEffect.None, MacConfig.MinimizeEffect);
            Assert.Equal(360, MacConfig.MinimizeDurationMs);
            Assert.True(MacConfig.AnimationEnabled);
            Assert.True(MacConfig.RenderOnDemand);
            Assert.Equal(MacTextRenderingMode.Auto, MacConfig.TextRenderingMode);
            Assert.Equal(MacTextRenderingMode.Auto, MacTextMetrics.TextRenderingMode);
            Assert.Equal(MacWindowMinimizeEffect.None, winA.MinimizeEffect);
            Assert.Equal(MacWindowMinimizeEffect.Genie, winB.MinimizeEffect);
        }
        finally
        {
            MacConfig.ThemeChanged -= onTheme;
            MacConfig.MinimizeEffectChanged -= onEffect;
            MacConfig.LanguageChanged -= onLang;
        }
    }

    [Fact]
    public void MacConfig_WeakReferenceDoesNotLeakCollectedWindowRoots()
    {
        WeakReference weakRef = AttachTemporaryWindowRoot();

        for (int i = 0; i < 4 && weakRef.IsAlive; i++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
        }

        // Trigger pruning via property read and theme update
        MacConfig.ToggleDarkMode();
        Assert.False(weakRef.IsAlive);
        Assert.Equal(0, MacConfig.AttachedWindowCount);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AttachTemporaryWindowRoot()
    {
        var tempRoot = new MacWindowRoot();
        _ = MacConfig.AttachWindow(tempRoot);
        return new WeakReference(tempRoot);
    }

    [Fact]
    public void FeedbackFacades_DegradeSafelyWhenUnregistered()
    {
        MacUIContext.Clear();

        Assert.False(MacUIContext.IsRegistered);
        Assert.False(MacMessage.Success("ok"));
        Assert.False(MacMessage.Info("info"));
        Assert.False(MacMessage.Warning("warn"));
        Assert.False(MacMessage.Error("err"));
        Assert.False(MacMessage.Clear());

        Assert.False(MacNotification.Info("Title", "Body"));
        Assert.False(MacNotification.Success("Title", "Body"));
        Assert.False(MacNotification.Warning("Title", "Body"));
        Assert.False(MacNotification.Error("Title", "Body"));
        Assert.False(MacNotification.Clear());

        Assert.False(MacModal.Info("Info", "Body"));
        Assert.False(MacModal.Warning("Warn", "Body"));
        Assert.False(MacModal.Confirm("Confirm", "Body"));
        Assert.False(MacModal.Destructive("Delete", "Body"));
        Assert.False(MacModal.ShowSheet("Sheet", new MacLabel("content")));
        Assert.False(MacModal.Dismiss());

        Assert.False(MacDrawerHost.IsOpen);
        Assert.False(MacDrawerHost.Open("Inspector", new MacLabel("details")));
        Assert.False(MacDrawerHost.Close());
    }

    [Fact]
    public void FeedbackFacades_WorkOutOfTheBoxWithMacAppBuilderBuildRootAndRenderCleanly()
    {
        MacWindowRoot root = MacApp.Create()
            .UseTitle("Unified Studio", "Facades")
            .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(MacLocalization.ChineseSimplified)
            .UseContent(new MacCard("Main", "Body"))
            .BuildRoot();

        Assert.True(MacUIContext.IsRegistered);
        Assert.Same(root, MacUIContext.Root);
        Assert.IsType<MacCard>(root.Content);
        Assert.IsType<MacFeedbackHost>(root.FeedbackOverlay);
        var host = (MacFeedbackHost)root.FeedbackOverlay!;
        Assert.False(host.HasActiveAnimation);

        // 1. Toasts (MacMessage)
        Assert.True(MacMessage.Success("保存成功"));
        Assert.True(MacMessage.Warning("磁盘空间偏低"));
        Assert.True(MacMessage.Error("连接超时"));
        Assert.Equal(3, MacUIContext.ToastManager!.Items.Count);
        Assert.True(host.HasActiveAnimation);

        // 2. Notifications (MacNotification)
        bool actionInvoked = false;
        Assert.True(MacNotification.Info("构建完成", "5 个目标框架均已通过", actionText: "查看", onAction: () => actionInvoked = true));
        Assert.Single(MacUIContext.NotificationCenter!.Items);
        Assert.Equal("Unified Studio", MacUIContext.NotificationCenter.Items[0].AppName);
        Assert.Equal("刚刚", MacUIContext.NotificationCenter.Items[0].TimestampText);
        Assert.False(actionInvoked);

        // 3. Drawer (MacDrawerHost)
        Assert.True(MacDrawerHost.Open("属性检查器", new MacLabel("Inspector Content"), "右侧抽屉", MacDrawerPlacement.Right, 380f));
        Assert.True(MacDrawerHost.IsOpen);
        Assert.Equal("属性检查器", MacUIContext.Drawer!.Title);
        Assert.Equal(380f, MacUIContext.Drawer.DrawerSize);
        Assert.Equal(MacDrawerPlacement.Right, MacUIContext.Drawer.Placement);

        // Render with overlays active
        root.StepAnimations(0.05);
        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(1024f, 680f));
        Assert.True(canvas.Records.Count > 0);
        Assert.Equal(0, canvas.SaveDepth);

        Assert.True(MacDrawerHost.Close());
        Assert.False(MacDrawerHost.IsOpen);

        // 4. Modals (Confirm, Destructive, Sheet, Dismiss)
        bool confirmed = false;
        bool cancelled = false;
        Assert.True(MacModal.Confirm("确认发布？", "将推送构建产物。", onConfirm: () => confirmed = true, onCancel: () => cancelled = true));
        var confirmDialog = Assert.IsType<MacAlertDialog>(root.ActiveOverlay);
        Assert.Equal("好", confirmDialog.PrimaryButton!.Text);
        Assert.Equal("取消", confirmDialog.SecondaryButton!.Text);
        confirmDialog.PrimaryButton.Click();
        Assert.True(confirmed);
        Assert.False(cancelled);
        Assert.Null(root.ActiveOverlay);

        bool deleted = false;
        Assert.True(MacModal.Destructive("删除项目", "此操作不可撤销。", onConfirm: () => deleted = true));
        var dangerDialog = Assert.IsType<MacAlertDialog>(root.ActiveOverlay);
        Assert.Null(dangerDialog.PrimaryButton);
        Assert.NotNull(dangerDialog.DestructiveButton);
        Assert.Equal("删除", dangerDialog.DestructiveButton!.Text);
        dangerDialog.DestructiveButton.Click();
        Assert.True(deleted);
        Assert.Null(root.ActiveOverlay);

        bool sheetConfirmed = false;
        Assert.True(MacModal.ShowSheet("导出配置", new MacLabel("表单内容"), "选择格式", onConfirm: () => sheetConfirmed = true));
        var sheet = Assert.IsType<MacSheet>(root.ActiveOverlay);
        Assert.Equal("导出配置", sheet.Title);
        Assert.Equal("选择格式", sheet.Subtitle);
        Assert.NotNull(sheet.Footer);
        canvas.Reset();
        root.RenderToCanvas(canvas, new MacSize(1024f, 680f));
        Assert.Equal(0, canvas.SaveDepth);
        Assert.True(MacModal.Dismiss());
        Assert.Null(root.ActiveOverlay);
        Assert.False(sheetConfirmed);

        // Clear toasts & notifications
        Assert.True(MacMessage.Clear());
        Assert.True(MacNotification.Clear());
        Assert.Empty(MacUIContext.ToastManager.Items);
        Assert.Empty(MacUIContext.NotificationCenter.Items);
    }

    [Fact]
    public void MacUIContext_NestedScopesRestorePreviousContextOnDispose()
    {
        var outerRoot = new MacWindowRoot();
        var innerRoot = new MacWindowRoot();
        var outerToast = new MacToastManager();
        var innerToast = new MacToastManager();

        using (MacUIContext.Register(outerRoot, toastManager: outerToast))
        {
            Assert.Same(outerRoot, MacUIContext.Root);
            using (MacUIContext.Register(innerRoot, toastManager: innerToast))
            {
                Assert.Same(innerRoot, MacUIContext.Root);
                Assert.True(MacMessage.Info("inner"));
                Assert.Single(innerToast.Items);
                Assert.Empty(outerToast.Items);
            }

            Assert.Same(outerRoot, MacUIContext.Root);
            Assert.True(MacMessage.Info("outer"));
            Assert.Single(outerToast.Items);
        }

        Assert.False(MacUIContext.IsRegistered);
    }

    [Fact]
    public async Task MacDispatcher_PostAndInvokeAsyncWorkHeadlessAndBound()
    {
        // Unbound (headless inline)
        Assert.False(MacDispatcher.IsBound);
        int inlineResult = await MacDispatcher.InvokeAsync(() => 21 * 2);
        Assert.Equal(42, inlineResult);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            MacDispatcher.InvokeAsync<int>(() => throw new InvalidOperationException("boom")));

        // Bound to mock host
        var fakeHost = new FakePlatformHost();
        MacDispatcher.Bind(fakeHost);
        Assert.True(MacDispatcher.IsBound);

        int posted = 0;
        MacDispatcher.Post(() => posted++);
        Task<string> asyncTask = MacDispatcher.InvokeAsync(() => "from-ui-thread");

        Assert.Equal(0, posted);
        Assert.False(asyncTask.IsCompleted);
        Assert.Equal(2, fakeHost.PendingUiActions.Count);

        fakeHost.DrainUiActions();

        Assert.Equal(1, posted);
        Assert.Equal("from-ui-thread", await asyncTask);

        MacDispatcher.Unbind();
        Assert.False(MacDispatcher.IsBound);
    }

    [Fact]
    public void MacDispatcher_DebounceCoalescesRapidCallsAndSupportsCancellation()
    {
        var completed = new ManualResetEventSlim(false);
        string? lastValue = null;
        int callCount = 0;

        MacDispatcher.Debounce("search", 60, () =>
        {
            Interlocked.Increment(ref callCount);
            lastValue = "first";
        });
        MacDispatcher.Debounce("search", 60, () =>
        {
            Interlocked.Increment(ref callCount);
            lastValue = "second";
        });
        MacDispatcher.Debounce("search", 60, () =>
        {
            Interlocked.Increment(ref callCount);
            lastValue = "final";
            completed.Set();
        });

        Assert.True(completed.Wait(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken));
        // Small grace period to ensure superseded callbacks do not fire late
        Thread.Sleep(40);
        Assert.Equal(1, Volatile.Read(ref callCount));
        Assert.Equal("final", lastValue);

        // Cancellation test
        int cancelledCount = 0;
        MacDispatcher.Debounce("cancel-me", 80, () => Interlocked.Increment(ref cancelledCount));
        Assert.True(MacDispatcher.CancelDebounce("cancel-me"));
        Assert.False(MacDispatcher.CancelDebounce("cancel-me"));
        Thread.Sleep(130);
        Assert.Equal(0, Volatile.Read(ref cancelledCount));
    }

    [Fact]
    public void MacDispatcher_ThrottleRateLimitsWithinInterval()
    {
        int runs = 0;
        Assert.True(MacDispatcher.Throttle("scroll-sync", 120, () => runs++));
        Assert.False(MacDispatcher.Throttle("scroll-sync", 120, () => runs++));
        Assert.False(MacDispatcher.Throttle("scroll-sync", 120, () => runs++));
        Assert.Equal(1, runs);

        Thread.Sleep(150);
        Assert.True(MacDispatcher.Throttle("scroll-sync", 120, () => runs++));
        Assert.Equal(2, runs);
    }

    [Fact]
    public void MacEventHub_PubSubOnceAndSnapshotSafetyWorkCleanly()
    {
        var received = new List<string>();
        int onceHits = 0;

        IDisposable? subA = null;
        IDisposable? subB = null;

        subA = MacEventHub.Subscribe<string>(msg =>
        {
            received.Add("A:" + msg);
            // Unsubscribe B mid-publish to verify snapshot + disposed guard
            subB?.Dispose();
        });

        subB = MacEventHub.Subscribe<string>(msg =>
        {
            received.Add("B:" + msg);
        });

        using IDisposable subOnce = MacEventHub.SubscribeOnce<string>(msg =>
        {
            onceHits++;
            received.Add("ONCE:" + msg);
        });

        Assert.Equal(3, MacEventHub.SubscriberCount<string>());

        MacEventHub.Publish("hello");
        Assert.Equal(new[] { "A:hello", "ONCE:hello" }, received);
        Assert.Equal(1, onceHits);
        Assert.Equal(1, MacEventHub.SubscriberCount<string>());

        MacEventHub.Publish("world");
        Assert.Equal(new[] { "A:hello", "ONCE:hello", "A:world" }, received);
        Assert.Equal(1, onceHits);

        subA.Dispose();
        Assert.Equal(0, MacEventHub.SubscriberCount<string>());

        // Early cancel of SubscribeOnce
        int cancelledOnce = 0;
        IDisposable early = MacEventHub.SubscribeOnce<int>(_ => cancelledOnce++);
        Assert.Equal(1, MacEventHub.SubscriberCount<int>());
        early.Dispose();
        MacEventHub.Publish(123);
        Assert.Equal(0, cancelledOnce);
    }

    [Fact]
    public void MacAppBuilder_ReadmeQuickStartSnippetCompilesAndRunsHeadless()
    {
        MacSwitch? capturedSwitch = null;
        MacPushButton? capturedToastBtn = null;

        MacWindowRoot root = MacApp.Create()
            .UseTitle("Hello MacUI.Sharp")
            .UseSize(960, 640)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(MacLocalization.ChineseSimplified)
            .UseMinimizeEffect(MacWindowMinimizeEffect.Genie)
            .UseContent(_ =>
            {
                var darkSwitch = new MacSwitch(false, "深色模式");
                darkSwitch.Toggled += isDark => MacConfig.SetDarkMode(isDark);
                capturedSwitch = darkSwitch;

                var toastBtn = new MacPushButton("弹出提示", MacButtonVariant.Primary);
                toastBtn.Clicked += () => MacMessage.Success("你好，MacUI.Sharp！");
                capturedToastBtn = toastBtn;

                return new MacCard("欢迎使用 MacUI.Sharp", "V0.1-RC")
                {
                    Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                        .AddRange(darkSwitch, toastBtn)
                }.WithMargin(24f);
            })
            .BuildRoot();

        Assert.Equal("Hello MacUI.Sharp", root.TitleBar.Title);
        Assert.False(root.Theme.IsDark);
        Assert.True(root.Theme.IsLiquidGlass);
        Assert.Equal(MacLocalization.ChineseSimplified, MacConfig.Language);
        Assert.Equal(MacWindowMinimizeEffect.Genie, MacConfig.MinimizeEffect);

        capturedSwitch!.Toggle();
        Assert.True(MacConfig.IsDark);
        Assert.True(root.Theme.IsDark);

        capturedToastBtn!.Click();
        Assert.Single(MacUIContext.ToastManager!.Items);
        Assert.Equal("你好，MacUI.Sharp！", MacUIContext.ToastManager.Items[0].Message);
        Assert.Equal(MacAlertSeverity.Success, MacUIContext.ToastManager.Items[0].Severity);

        var canvas = new RecordingCanvas();
        root.RenderToCanvas(canvas, new MacSize(960f, 640f));
        Assert.True(canvas.Records.Count > 0);
        Assert.Equal(0, canvas.SaveDepth);
    }

    [Fact]
    public void MacAppBuilder_RunWiresHostWindowOptionsLifecycleAndCleanup()
    {
        var fakeHost = new FakePlatformHost();
        bool configured = false;
        bool boundDuringRun = false;
        bool registeredDuringRun = false;
        MacWindowRoot? capturedRoot = null;

        fakeHost.OnRun = _ =>
        {
            boundDuringRun = MacDispatcher.IsBound;
            registeredDuringRun = MacUIContext.IsRegistered;
        };

        MacApp.Create()
            .UseHost(fakeHost)
            .UseTitle("Runner Test", "Subtitle")
            .UseSize(840, 560, 500, 360)
            .UseBorderlessChrome(false)
            .UseResizable(false)
            .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Green)
            .UseLanguage(MacLocalization.ChineseSimplified)
            .UseMinimizeEffect(MacWindowMinimizeEffect.Scale, 280)
            .UseRenderOnDemand(false)
            .UseTargetFps(120)
            .UseSoftwareRenderer(true)
            .UseTextRendering(MacTextRenderingMode.ClearTypeGridFit)
            .UseHighDpi(false)
            .UseSidebar(_ =>
            {
                var sidebar = new MacSidebar();
                sidebar.AddItem(new MacSidebarItem("home", "首页", MacIconGlyph.Overview));
                return sidebar;
            })
            .UseContent(_ => new MacLabel("Hello"))
            .ConfigureWindow((root, win) =>
            {
                configured = true;
                capturedRoot = root;
                Assert.Same(fakeHost.CreatedWindow, win);
            })
            .Run();

        Assert.True(configured);
        Assert.True(boundDuringRun);
        Assert.True(registeredDuringRun);
        Assert.NotNull(capturedRoot);
        Assert.NotNull(capturedRoot!.Sidebar);

        Assert.NotNull(fakeHost.LastWindowOptions);
        Assert.Equal("Runner Test", fakeHost.LastWindowOptions!.Title);
        Assert.Equal(840, fakeHost.LastWindowOptions.Width);
        Assert.Equal(560, fakeHost.LastWindowOptions.Height);
        Assert.Equal(500, fakeHost.LastWindowOptions.MinWidth);
        Assert.Equal(360, fakeHost.LastWindowOptions.MinHeight);
        Assert.False(fakeHost.LastWindowOptions.BorderlessCustomChrome);
        Assert.False(fakeHost.LastWindowOptions.Resizable);
        Assert.Equal(MacWindowMinimizeEffect.Scale, fakeHost.LastWindowOptions.TransitionOptions.MinimizeEffect);
        Assert.Equal(280, fakeHost.LastWindowOptions.TransitionOptions.DurationMs);

        Assert.NotNull(fakeHost.LastPlatformOptions);
        Assert.False(fakeHost.LastPlatformOptions!.RenderOnDemand);
        Assert.Equal(120, fakeHost.LastPlatformOptions.TargetFps);
        Assert.False(fakeHost.LastPlatformOptions.EnablePerMonitorDpi);
        Assert.Equal(MacTextRenderingMode.ClearTypeGridFit, MacConfig.TextRenderingMode);
        Assert.Single(fakeHost.LastPlatformOptions.PreferredBackends);
        Assert.Equal(RenderBackendType.Software, fakeHost.LastPlatformOptions.PreferredBackends[0]);

        // Lifecycle cleanup after Run() returns
        Assert.False(MacDispatcher.IsBound);
        Assert.False(MacUIContext.IsRegistered);
        Assert.True(fakeHost.CreatedWindow!.IsDisposed);
        Assert.False(fakeHost.IsDisposed); // caller-owned host via UseHost() is not disposed

        // UseHostFactory owns and disposes the created host on exit
        FakePlatformHost? factoryHost = null;
        MacApp.Create()
            .UseHostFactory(() => factoryHost = new FakePlatformHost())
            .UseContent(new MacLabel("Factory"))
            .Run();

        Assert.NotNull(factoryHost);
        Assert.True(factoryHost!.IsDisposed);
    }

    private sealed class FakePlatformHost : IPlatformHost
    {
        public string PlatformName => "FakeHost";
        public Queue<Action> PendingUiActions { get; } = new();
        public MacWindowOptions? LastWindowOptions { get; private set; }
        public MacPlatformOptions? LastPlatformOptions { get; private set; }
        public FakePlatformWindow? CreatedWindow { get; private set; }
        public Action<IPlatformWindow>? OnRun { get; set; }
        public bool IsDisposed { get; private set; }

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        {
            LastWindowOptions = windowOptions;
            LastPlatformOptions = platformOptions;
            CreatedWindow = new FakePlatformWindow
            {
                Title = windowOptions.Title,
                ClientSize = new MacSize(windowOptions.Width, windowOptions.Height),
                MinimizeEffect = windowOptions.TransitionOptions.MinimizeEffect,
                MinimizeEffectDurationMs = windowOptions.TransitionOptions.DurationMs
            };
            return CreatedWindow;
        }

        public void Run(IPlatformWindow mainWindow)
        {
            OnRun?.Invoke(mainWindow);
            DrainUiActions();
        }

        public void RequestExit()
        {
        }

        public void PostToUiThread(Action action)
        {
            PendingUiActions.Enqueue(action);
        }

        public void DrainUiActions()
        {
            while (PendingUiActions.Count > 0)
            {
                Action action = PendingUiActions.Dequeue();
                action();
            }
        }

        public void Dispose()
        {
            IsDisposed = true;
            CreatedWindow?.Dispose();
        }
    }

    private sealed class FakePlatformWindow : IPlatformWindow
    {
        public IntPtr NativeHandle => IntPtr.Zero;
        public MacSize ClientSize { get; set; } = new(960f, 640f);
        public float DpiScale => 1f;
        public bool SupportsPerPixelTransparency { get; set; } = true;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive => true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackend => RenderBackendType.Software;
        public string RendererDescription => "Fake";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "Fake", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; }
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost { get; set; }
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }
        public MacImageSource? WindowIcon { get; private set; }
        public MacWindowBackdropType Backdrop { get; private set; }
        public MacTaskbarProgressState TaskbarProgressState { get; private set; }
        public double TaskbarProgressValue { get; private set; }
        public bool IsDisposed { get; private set; }

        public event Action<IMacCanvas, MacSize, float>? RenderFrame;
        public event Action<MacSize>? Resized;
        public event Action<float>? DpiChanged;
        public event Action<MacPointerEventArgs>? PointerMoved;
        public event Action<MacPointerEventArgs>? PointerPressed;
        public event Action<MacPointerEventArgs>? PointerReleased;
        public event Action? PointerExited;
        public event Action<MacScrollEventArgs>? ScrollWheel;
        public event Action<MacKeyEventArgs>? KeyDown;
        public event Action<MacKeyEventArgs>? KeyUp;
        public event Action<MacTextInputEventArgs>? TextInput;
        public event Action<MacImeCompositionEventArgs>? ImeComposition;
        public event Action<bool>? ActivationChanged;
        public event Action<MacWindowClosingEventArgs>? Closing;
        public event Action<MacFileDropEventArgs>? FilesDropped;
        public event Action<MacThemeMode>? SystemThemeChanged;
        public event Action? Closed;

        public void Show()
        {
        }

        public void Close()
        {
            var args = new MacWindowClosingEventArgs(MacWindowCloseReason.Programmatic);
            Closing?.Invoke(args);
            if (!args.Cancel)
                Closed?.Invoke();
        }

        public void Minimize()
        {
        }

        public void ToggleMaximize()
        {
        }

        public void BeginWindowDrag()
        {
        }

        public void SetCursor(MacCursorType cursor)
        {
        }

        public void Invalidate()
        {
        }

        public void PlayMinimizeEffectPreview()
        {
        }

        public void PlayMaximizeEffectPreview()
        {
        }

        public void SetImeCaretRect(MacRect dipRect)
        {
        }

        public void SetWindowIcon(MacImageSource? icon)
        {
            WindowIcon = icon;
        }

        public void SetBackdrop(MacWindowBackdropType backdrop)
        {
            Backdrop = backdrop;
        }

        public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0)
        {
            TaskbarProgressState = state;
            TaskbarProgressValue = progress;
        }

        public void Dispose()
        {
            IsDisposed = true;
            _ = RenderFrame;
            _ = Resized;
            _ = DpiChanged;
            _ = PointerMoved;
            _ = PointerPressed;
            _ = PointerReleased;
            _ = PointerExited;
            _ = ScrollWheel;
            _ = KeyDown;
            _ = KeyUp;
            _ = TextInput;
            _ = ImeComposition;
            _ = ActivationChanged;
            _ = Closing;
            _ = FilesDropped;
            _ = SystemThemeChanged;
        }
    }
}
