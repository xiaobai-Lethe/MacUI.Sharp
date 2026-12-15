using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using MacNotes.Services;
using MacNotes.ViewModels;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;

namespace MacNotes;

/// <summary>
/// Entry point for the MacNotes real-world Apple Notes-style Markdown desktop reference application
/// built with <see cref="MacDesktopApp"/>, MVVM (<see cref="MacNotesViewModel"/>), multi-window
/// <see cref="MacWindowManager"/>, built-in <c>F12</c> DevTools, and headless Retina PNG export.
/// </summary>
public static class Program
{
    private const int DefaultWindowWidth = 1280;
    private const int DefaultWindowHeight = 800;
    private const float RetinaDpiScale = 2.0f;

    private const int LiveSmokeMinMs = 150;
    private const int LiveSmokeMaxMs = 15000;
    private const int LiveSmokeDefaultFallbackMs = 500;
    private const int LiveSmokeCloseGraceMs = 400;
    private const int LiveSmokeWatchdogExtraMs = 8000;

    /// <summary>
    /// Application entry point supporting interactive desktop launch, offscreen 2x Retina PNG export
    /// (<c>--screenshot</c>), and automated live native window smoke testing (<c>--live-smoke-ms</c>).
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>Process exit code (<c>0</c> on success).</returns>
    [STAThread]
    public static int Main(string[] args)
    {
        MacDesktopApp.EnsurePlatformRegistered();

        CliOptions options = ParseArgs(args ?? Array.Empty<string>());

        if (options.ShowHelp)
        {
            PrintUsage();
            return 0;
        }

        if (!string.IsNullOrWhiteSpace(options.ScreenshotPath))
        {
            return RunHeadlessScreenshot(options);
        }

        return RunInteractiveDesktopApp(options);
    }

    private static int RunHeadlessScreenshot(CliOptions options)
    {
        var logicalSize = new MacSize(options.Width, options.Height);

        using MacNotesViewModel vm = CreateConfiguredViewModel(options, enablePersistence: false);
        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(
            viewModel: vm,
            enableDevTools: true,
            openDevTools: options.OpenDevTools);

        root.StepAnimations(0.42);

        SkiaSnapshotExporter.RenderToPngFile(
            options.ScreenshotPath!,
            logicalSize,
            RetinaDpiScale,
            (canvas, size) =>
            {
                if (options.OpenDevTools)
                {
                    // Warm-up pass populates MacWindowRoot.Telemetry and DevTools visual snapshots before final paint.
                    root.RenderToCanvas(canvas, size);
                    root.InvalidateVisual(null);
                }

                root.RenderToCanvas(canvas, size);
            });

        int pxWidth = (int)Math.Ceiling(options.Width * RetinaDpiScale);
        int pxHeight = (int)Math.Ceiling(options.Height * RetinaDpiScale);
        Console.WriteLine(
            $"Saved MacNotes Retina snapshot ({pxWidth.ToString(CultureInfo.InvariantCulture)}x{pxHeight.ToString(CultureInfo.InvariantCulture)} px, " +
            $"theme={(options.IsDark ? "dark" : "light")}, style={(options.UseLiquidGlass ? "liquid" : "classic")}, " +
            $"lang={options.Language}, devtools={options.OpenDevTools}) -> {options.ScreenshotPath}");
        return 0;
    }

    private static int RunInteractiveDesktopApp(CliOptions options)
    {
        bool isLiveSmoke = options.LiveSmokeMs.HasValue;
        using MacNotesViewModel vm = CreateConfiguredViewModel(options, enablePersistence: !isLiveSmoke);
        using LiveSmokeSession? liveSmoke = isLiveSmoke
            ? new LiveSmokeSession(options.LiveSmokeMs!.Value)
            : null;

        try
        {
            MacAppBuilder builder = MacDesktopApp.Create()
                .UseTitle("MacNotes")
                .UseSize(options.Width, options.Height, minWidth: 860, minHeight: 560)
                .UseTheme(vm.CurrentTheme)
                .UseLanguage(options.Language)
                .UseSoftwareRenderer(options.ForceSoftware)
                .PreferWayland(options.PreferWayland)
                .UseDevTools(MacKey.F12)
                .UseContent(root => MacNotesWindowFactory.MountWorkspace(root, vm))
                .ConfigureWindow((root, window) =>
                {
                    if (options.OpenDevTools)
                        root.DevToolsOverlay?.Open();

                    if (window is IWindowTitleBarThemeCapability initialThemeHint)
                        initialThemeHint.SetDarkTitleBarHint(root.Theme.IsDark);

                    root.ThemeChanged += theme =>
                    {
                        MacConfig.SetTheme(theme);
                        if (window is IWindowTitleBarThemeCapability titleBarTheme)
                            titleBarTheme.SetDarkTitleBarHint(theme.IsDark);
                    };

                    root.Closing += _ =>
                    {
                        if (!isLiveSmoke && vm.Store.HasUnsavedChanges)
                            vm.FlushAutoSave();
                    };

                    if (liveSmoke != null)
                    {
                        IPlatformHost? host = MacWindowManager.Host ?? MacUIContext.Host;
                        liveSmoke.Attach(host, window);
                        liveSmoke.SubscribeRenderFrame(window);
                        window.Closed += () => liveSmoke.MarkLoopExited();
                        liveSmoke.Start();
                    }
                });

            builder.Run();
        }
        finally
        {
            liveSmoke?.MarkLoopExited();
            if (!isLiveSmoke && vm.Store.HasUnsavedChanges)
                vm.FlushAutoSave();
        }

        return liveSmoke != null ? liveSmoke.CompleteAndReport() : 0;
    }

    private static MacNotesViewModel CreateConfiguredViewModel(CliOptions options, bool enablePersistence)
    {
        MacLocalization.Current.CurrentLanguage = options.Language;

        NoteStore store = NoteStore.CreateSampleStore();
        if (enablePersistence)
        {
            string? autoSavePath = ResolveAutoSavePath(options.DataPath);
            if (!string.IsNullOrWhiteSpace(autoSavePath))
            {
                store.AutoSavePath = autoSavePath;
                if (File.Exists(autoSavePath!))
                    store.LoadFromFile(autoSavePath!);
            }
        }

        var vm = new MacNotesViewModel(store);
        vm.IsDarkMode.Value = options.IsDark;
        vm.UseLiquidGlass.Value = options.UseLiquidGlass;
        if (options.BrandAccent.HasValue)
            vm.SetBrandAccent(options.BrandAccent.Value);

        return vm;
    }

    private static string? ResolveAutoSavePath(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return Path.GetFullPath(explicitPath!.Trim());

        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
                return null;

            return Path.Combine(Path.Combine(localAppData, "MacNotes"), "notes.json");
        }
        catch
        {
            return null;
        }
    }

    private static CliOptions ParseArgs(string[] args)
    {
        var opts = new CliOptions();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.IsNullOrWhiteSpace(arg))
                continue;

            if (string.Equals(arg, "--screenshot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.ScreenshotPath = args[++i];
            }
            else if (arg.StartsWith("--screenshot=", StringComparison.OrdinalIgnoreCase))
            {
                opts.ScreenshotPath = arg.Substring("--screenshot=".Length);
            }
            else if ((string.Equals(arg, "--theme", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(arg, "--mode", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
            {
                ApplyThemeMode(opts, args[++i]);
            }
            else if (arg.StartsWith("--theme=", StringComparison.OrdinalIgnoreCase))
            {
                ApplyThemeMode(opts, arg.Substring("--theme=".Length));
            }
            else if (arg.StartsWith("--mode=", StringComparison.OrdinalIgnoreCase))
            {
                ApplyThemeMode(opts, arg.Substring("--mode=".Length));
            }
            else if (string.Equals(arg, "--dark", StringComparison.OrdinalIgnoreCase))
            {
                opts.IsDark = true;
            }
            else if (string.Equals(arg, "--light", StringComparison.OrdinalIgnoreCase))
            {
                opts.IsDark = false;
            }
            else if (string.Equals(arg, "--style", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                ApplyVisualStyle(opts, args[++i]);
            }
            else if (arg.StartsWith("--style=", StringComparison.OrdinalIgnoreCase))
            {
                ApplyVisualStyle(opts, arg.Substring("--style=".Length));
            }
            else if (string.Equals(arg, "--classic", StringComparison.OrdinalIgnoreCase))
            {
                opts.UseLiquidGlass = false;
            }
            else if (string.Equals(arg, "--liquid", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(arg, "--glass", StringComparison.OrdinalIgnoreCase))
            {
                opts.UseLiquidGlass = true;
            }
            else if (string.Equals(arg, "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.Language = MacLocalization.NormalizeLanguageCode(args[++i]);
            }
            else if (arg.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase))
            {
                opts.Language = MacLocalization.NormalizeLanguageCode(arg.Substring("--lang=".Length));
            }
            else if (string.Equals(arg, "--en", StringComparison.OrdinalIgnoreCase))
            {
                opts.Language = MacLocalization.English;
            }
            else if (string.Equals(arg, "--zh", StringComparison.OrdinalIgnoreCase))
            {
                opts.Language = MacLocalization.ChineseSimplified;
            }
            else if (string.Equals(arg, "--accent", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.BrandAccent = TryParseAccentColor(args[++i]);
            }
            else if (arg.StartsWith("--accent=", StringComparison.OrdinalIgnoreCase))
            {
                opts.BrandAccent = TryParseAccentColor(arg.Substring("--accent=".Length));
            }
            else if (string.Equals(arg, "--data", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                opts.DataPath = args[++i];
            }
            else if (arg.StartsWith("--data=", StringComparison.OrdinalIgnoreCase))
            {
                opts.DataPath = arg.Substring("--data=".Length);
            }
            else if (string.Equals(arg, "--width", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) &&
                    w >= 400 && w <= 4096)
                {
                    opts.Width = w;
                }
            }
            else if (string.Equals(arg, "--height", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) &&
                    h >= 300 && h <= 4096)
                {
                    opts.Height = h;
                }
            }
            else if (string.Equals(arg, "--devtools", StringComparison.OrdinalIgnoreCase))
            {
                opts.OpenDevTools = true;
            }
            else if (string.Equals(arg, "--software", StringComparison.OrdinalIgnoreCase))
            {
                opts.ForceSoftware = true;
            }
            else if (string.Equals(arg, "--wayland", StringComparison.OrdinalIgnoreCase))
            {
                opts.PreferWayland = true;
            }
            else if (string.Equals(arg, "--live-smoke-ms", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < args.Length)
                {
                    string next = args[i + 1];
                    if (long.TryParse(next.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ||
                        !next.StartsWith("-", StringComparison.Ordinal))
                    {
                        i++;
                        opts.LiveSmokeMs = ParseLiveSmokeMs(next);
                    }
                    else
                    {
                        opts.LiveSmokeMs = LiveSmokeDefaultFallbackMs;
                    }
                }
                else
                {
                    opts.LiveSmokeMs = LiveSmokeDefaultFallbackMs;
                }
            }
            else if (arg.StartsWith("--live-smoke-ms=", StringComparison.OrdinalIgnoreCase))
            {
                opts.LiveSmokeMs = ParseLiveSmokeMs(arg.Substring("--live-smoke-ms=".Length));
            }
            else if (string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase))
            {
                opts.ShowHelp = true;
            }
        }

        return opts;
    }

    private static void ApplyThemeMode(CliOptions opts, string raw)
    {
        string token = raw.Trim().ToLowerInvariant();
        opts.IsDark = token == "dark";
    }

    private static void ApplyVisualStyle(CliOptions opts, string raw)
    {
        string token = raw.Trim().ToLowerInvariant();
        opts.UseLiquidGlass = token != "classic" && token != "sequoia";
    }

    private static MacColor? TryParseAccentColor(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        string token = raw.Trim().ToLowerInvariant();
        switch (token)
        {
            case "blue":
                return MacColor.FromHex("#0A84FF");
            case "amber":
            case "orange":
            case "yellow":
                return MacColor.FromHex("#FF9F0A");
            case "purple":
            case "violet":
                return MacColor.FromHex("#AF52DE");
            case "green":
            case "emerald":
                return MacColor.FromHex("#30D158");
            case "rose":
            case "pink":
            case "red":
                return MacColor.FromHex("#FF375F");
            default:
                try
                {
                    return MacColor.FromHex(raw);
                }
                catch
                {
                    return null;
                }
        }
    }

    private static int ParseLiveSmokeMs(string raw)
    {
        if (long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed))
        {
            if (parsed < LiveSmokeMinMs)
                return LiveSmokeMinMs;
            if (parsed > LiveSmokeMaxMs)
                return LiveSmokeMaxMs;
            return (int)parsed;
        }

        return LiveSmokeDefaultFallbackMs;
    }

    private static void PrintUsage()
    {
        Console.WriteLine($"MacNotes — MacUI.Sharp {MacFrameworkInfo.Version} Reference Markdown Notes Studio");
        Console.WriteLine("跨平台仿 Apple Notes 三栏 Markdown 笔记应用（基于 SkiaSharp 高分屏渲染API 与零反射 MVVM）。");
        Console.WriteLine("Usage: MacNotes [options]");
        Console.WriteLine("  --theme <light|dark>           Initial appearance mode (default: light)");
        Console.WriteLine("  --dark / --light               Shorthand appearance flags");
        Console.WriteLine("  --style <classic|liquid>       Visual style: Classic Sequoia or Liquid Glass (default: liquid)");
        Console.WriteLine("  --classic / --liquid           Shorthand visual style flags");
        Console.WriteLine("  --lang <zh|en>                 Initial UI language (default: zh-CN)");
        Console.WriteLine("  --en / --zh                    Shorthand language flags");
        Console.WriteLine("  --accent <blue|amber|purple|green|rose|#RRGGBB>  Custom OKLCH brand accent");
        Console.WriteLine("  --data <path.json>             Custom JSON persistence file path");
        Console.WriteLine("  --width <400..4096>            Window logical width in DIPs (default: 1280)");
        Console.WriteLine("  --height <300..4096>           Window logical height in DIPs (default: 800)");
        Console.WriteLine("  --devtools                     Open built-in F12 DevTools inspector overlay on launch");
        Console.WriteLine("  --software                     Force CPU Skia Software rasterizer");
        Console.WriteLine("  --wayland                      Prefer native Wayland on Linux sessions");
        Console.WriteLine("  --screenshot <path.png>        Render 2x Retina PNG snapshot offscreen and exit");
        Console.WriteLine("  --live-smoke-ms <150..15000>   Run live native window smoke test and emit MACNOTES_LIVE_SMOKE_OK");
        Console.WriteLine("  -h, --help                     Show this help message");
    }

    private sealed class LiveSmokeSession : IDisposable
    {
        private readonly int _targetMs;
        private readonly int _watchdogMs;
        private readonly Stopwatch _stopwatch = new();
        private readonly ManualResetEventSlim _loopExitedEvent = new(false);
        private readonly ManualResetEventSlim _cleanupFinishedEvent = new(false);

        private IPlatformHost? _host;
        private IPlatformWindow? _window;
        private Action<IMacCanvas, MacSize, float>? _renderFrameHandler;
        private Thread? _controllerThread;
        private string _platformName = PlatformInfo.IsWindows ? "Windows (Win32)" : "Linux";
        private int _activeBackendRaw = (int)RenderBackendType.Auto;
        private long _renderedFrames;
        private long _elapsedMs;
        private int _loopExited;
        private int _completed;
        private bool _disposed;

        public LiveSmokeSession(int targetMs)
        {
            _targetMs = targetMs;
            _watchdogMs = targetMs + LiveSmokeWatchdogExtraMs;
        }

        public void Attach(IPlatformHost? host, IPlatformWindow window)
        {
            _host = host;
            _window = window;
            if (host != null)
                Volatile.Write(ref _platformName, host.PlatformName);
            Volatile.Write(ref _activeBackendRaw, (int)window.ActiveBackend);
        }

        public void SubscribeRenderFrame(IPlatformWindow window)
        {
            UnsubscribeRenderFrame();
            _window = window;
            _renderFrameHandler = OnRenderFrame;
            window.RenderFrame += _renderFrameHandler;
        }

        public void Start()
        {
            _stopwatch.Restart();
            var thread = new Thread(RunController)
            {
                IsBackground = true,
                Name = "MacNotes.LiveSmoke"
            };
            _controllerThread = thread;
            thread.Start();
        }

        public void MarkLoopExited()
        {
            UnsubscribeRenderFrame();
            if (Interlocked.Exchange(ref _loopExited, 1) == 0)
            {
                Interlocked.Exchange(ref _elapsedMs, _stopwatch.ElapsedMilliseconds);
                try { _loopExitedEvent.Set(); } catch (ObjectDisposedException) { }
            }
        }

        public int CompleteAndReport()
        {
            if (Interlocked.CompareExchange(ref _completed, 1, 0) != 0)
                return 124;

            try { _cleanupFinishedEvent.Set(); } catch (ObjectDisposedException) { }

            long frames = Interlocked.Read(ref _renderedFrames);
            long elapsedMs = Interlocked.Read(ref _elapsedMs);
            string platform = Volatile.Read(ref _platformName);
            RenderBackendType backend = (RenderBackendType)Volatile.Read(ref _activeBackendRaw);

            if (frames < 1)
            {
                Console.Error.WriteLine(
                    $"MACNOTES_LIVE_SMOKE_FAILED reason=no_frames_rendered platform={platform} backend={backend} " +
                    $"frames={frames.ToString(CultureInfo.InvariantCulture)} elapsedMs={elapsedMs.ToString(CultureInfo.InvariantCulture)}");
                Console.Error.Flush();
                return 1;
            }

            Console.Out.WriteLine(
                $"MACNOTES_LIVE_SMOKE_OK platform={platform} backend={backend} " +
                $"frames={frames.ToString(CultureInfo.InvariantCulture)} elapsedMs={elapsedMs.ToString(CultureInfo.InvariantCulture)}");
            Console.Out.Flush();
            return 0;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            UnsubscribeRenderFrame();
            Interlocked.Exchange(ref _completed, 1);
            Interlocked.Exchange(ref _loopExited, 1);
            try { _loopExitedEvent.Set(); } catch (ObjectDisposedException) { }
            try { _cleanupFinishedEvent.Set(); } catch (ObjectDisposedException) { }

            Thread? controller = _controllerThread;
            bool joined = controller == null || controller.Join(1000);
            if (joined)
            {
                _loopExitedEvent.Dispose();
                _cleanupFinishedEvent.Dispose();
            }
        }

        private void OnRenderFrame(IMacCanvas canvas, MacSize size, float dpiScale)
        {
            Interlocked.Increment(ref _renderedFrames);
            IPlatformWindow? window = _window;
            if (window != null)
                Volatile.Write(ref _activeBackendRaw, (int)window.ActiveBackend);
        }

        private void UnsubscribeRenderFrame()
        {
            Action<IMacCanvas, MacSize, float>? handler = _renderFrameHandler;
            IPlatformWindow? window = _window;
            if (handler != null && window != null)
            {
                try { window.RenderFrame -= handler; } catch { }
            }

            _renderFrameHandler = null;
        }

        private void RunController()
        {
            if (!TryWait(_loopExitedEvent, _targetMs))
            {
                TryPostUiAction(() =>
                {
                    IPlatformWindow? window = _window;
                    IPlatformHost? host = _host;
                    if (window != null)
                    {
                        try { window.Close(); } catch { }
                    }

                    // On Win32, Close() posts WM_CLOSE asynchronously; let the loop pump WM_CLOSE -> WM_DESTROY
                    // cleanly first before escalating to host.RequestExit() after the brief grace period.
                    if (host != null && !PlatformInfo.IsWindows)
                    {
                        try { host.RequestExit(); } catch { }
                    }
                });

                if (!TryWait(_loopExitedEvent, LiveSmokeCloseGraceMs))
                {
                    TryPostUiAction(() =>
                    {
                        IPlatformHost? host = _host;
                        if (host != null)
                        {
                            try { host.RequestExit(); } catch { }
                        }
                    });

                    if (Volatile.Read(ref _loopExited) == 0)
                    {
                        IPlatformHost? host = _host;
                        if (host != null)
                        {
                            try { host.RequestExit(); } catch { }
                        }
                    }
                }
            }

            long remainingMs = _watchdogMs - _stopwatch.ElapsedMilliseconds;
            int waitMs = remainingMs > 0
                ? (remainingMs > int.MaxValue ? int.MaxValue : (int)remainingMs)
                : 0;

            if (waitMs > 0 && TryWait(_cleanupFinishedEvent, waitMs))
                return;

            if (TryIsSet(_cleanupFinishedEvent))
                return;

            if (Interlocked.CompareExchange(ref _completed, 1, 0) == 0)
            {
                long frames = Interlocked.Read(ref _renderedFrames);
                long elapsedMs = _stopwatch.ElapsedMilliseconds;
                string platform = Volatile.Read(ref _platformName);
                RenderBackendType backend = (RenderBackendType)Volatile.Read(ref _activeBackendRaw);
                Console.Error.WriteLine(
                    $"MACNOTES_LIVE_SMOKE_TIMEOUT platform={platform} backend={backend} " +
                    $"frames={frames.ToString(CultureInfo.InvariantCulture)} elapsedMs={elapsedMs.ToString(CultureInfo.InvariantCulture)} " +
                    $"targetMs={_targetMs.ToString(CultureInfo.InvariantCulture)} watchdogMs={_watchdogMs.ToString(CultureInfo.InvariantCulture)}");
                Console.Error.Flush();
                Environment.Exit(124);
            }
        }

        private void TryPostUiAction(Action action)
        {
            if (Volatile.Read(ref _loopExited) != 0 || !MacDispatcher.IsBound)
                return;

            try
            {
                MacDispatcher.Post(() =>
                {
                    if (Volatile.Read(ref _loopExited) != 0)
                        return;

                    action();
                });
            }
            catch
            {
                // Host may have already exited or disposed concurrently.
            }
        }

        private static bool TryWait(ManualResetEventSlim waitEvent, int millisecondsTimeout)
        {
            try
            {
                return waitEvent.Wait(millisecondsTimeout);
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        }

        private static bool TryIsSet(ManualResetEventSlim waitEvent)
        {
            try
            {
                return waitEvent.IsSet;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        }
    }

    private sealed class CliOptions
    {
        public string? ScreenshotPath { get; set; }
        public string? DataPath { get; set; }
        public int? LiveSmokeMs { get; set; }
        public string Language { get; set; } = MacLocalization.ChineseSimplified;
        public bool IsDark { get; set; }
        public bool UseLiquidGlass { get; set; } = true;
        public MacColor? BrandAccent { get; set; }
        public bool OpenDevTools { get; set; }
        public int Width { get; set; } = DefaultWindowWidth;
        public int Height { get; set; } = DefaultWindowHeight;
        public bool ForceSoftware { get; set; }
        public bool PreferWayland { get; set; }
        public bool ShowHelp { get; set; }
    }
}
