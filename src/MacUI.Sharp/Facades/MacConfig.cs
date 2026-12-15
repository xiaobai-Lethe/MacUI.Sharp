using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Facades;

/// <summary>
/// Subpixel LCD panel geometry hint used for text anti-aliasing on opaque surfaces.
/// </summary>
public enum MacSubpixelGeometry
{
    /// <summary>
    /// Automatically selects subpixel LCD geometry from the host platform or defaults to standard RGB horizontal ordering.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Subpixel geometry is unknown; falls back to grayscale text anti-aliasing.
    /// </summary>
    Unknown = 1,

    /// <summary>
    /// Horizontal Red-Green-Blue subpixel stripe ordering (standard desktop LCD panels).
    /// </summary>
    RgbHorizontal = 2,

    /// <summary>
    /// Horizontal Blue-Green-Red subpixel stripe ordering.
    /// </summary>
    BgrHorizontal = 3,

    /// <summary>
    /// Vertical Red-Green-Blue subpixel stripe ordering (for example, portrait-rotated panels).
    /// </summary>
    RgbVertical = 4,

    /// <summary>
    /// Vertical Blue-Green-Red subpixel stripe ordering.
    /// </summary>
    BgrVertical = 5
}

/// <summary>
/// Global AntdUI-inspired configuration hub for MacUI.Sharp controlling active theme appearance,
/// visual style (Classic Sequoia vs. Liquid Glass), accent color, runtime language, animation toggles,
/// on-demand rendering, and window minimize/restore transition effects.
/// Changes automatically synchronize to all attached <see cref="MacWindowRoot"/> and <see cref="IPlatformWindow"/> instances.
/// </summary>
public static class MacConfig
{
    private const int DefaultMinimizeDurationMs = 360;
    private const int DefaultMaximizeDurationMs = 280;
    private const int MinMinimizeDurationMs = 80;
    private const int MaxMinimizeDurationMs = 2000;
    private const double DefaultPageTransitionDurationSeconds = 0.28;
    private const double MinPageTransitionDurationSeconds = 0.06;
    private const double MaxPageTransitionDurationSeconds = 1.5;
    private const float DefaultLiquidGlassRefractionStrength = 0.35f;
    private const float MinDpiScaleChangeDelta = 0.01f;

    private static readonly object Sync = new();
    private static readonly List<AttachedWindowEntry> AttachedWindows = new();

    private static int _nextAttachmentId;
    private static MacTheme _theme = MacTheme.Light(MacVisualStyle.Classic, MacAccentColor.Blue);
    private static bool _animationEnabled = true;
    private static bool _reduceMotion;
    private static MacPageTransitionKind _defaultPageTransition = MacPageTransitionKind.SlideVertical;
    private static double _pageTransitionDurationSeconds = DefaultPageTransitionDurationSeconds;
    private static bool _enableThemeTransition = true;
    private static bool _renderOnDemand = true;
    private static bool _followSystemTheme;
    private static MacWindowBackdropType _backdrop = MacWindowBackdropType.None;
    private static MacWindowMinimizeEffect _minimizeEffect = MacWindowMinimizeEffect.None;
    private static int _minimizeDurationMs = DefaultMinimizeDurationMs;
    private static MacWindowMaximizeEffect _maximizeEffect = MacWindowMaximizeEffect.SmoothMorph;
    private static int _maximizeDurationMs = DefaultMaximizeDurationMs;
    private static MacPerformanceMode _performanceMode = MacPerformanceMode.Balanced;
    private static MacFrameRateLimitMode _frameRateMode = MacFrameRateLimitMode.AutoVSync;
    private static int _targetFps;
    private static bool _liquidGlassRefractionEnabled = true;
    private static float _liquidGlassRefractionStrength = DefaultLiquidGlassRefractionStrength;
    private static MacSubpixelGeometry _preferredSubpixelGeometry = MacSubpixelGeometry.Auto;

    static MacConfig()
    {
        MacLocalization.Current.LanguageChanged += OnLocalizationLanguageChanged;
    }

    /// <summary>
    /// Raised whenever the global <see cref="Theme"/> changes (mode, visual style, or accent color).
    /// </summary>
    public static event Action<MacTheme>? ThemeChanged;

    /// <summary>
    /// Raised whenever <see cref="MinimizeEffect"/> or <see cref="MinimizeDurationMs"/> changes.
    /// </summary>
    public static event Action<MacWindowMinimizeEffect, int>? MinimizeEffectChanged;

    /// <summary>
    /// Raised whenever <see cref="MaximizeEffect"/> or <see cref="MaximizeDurationMs"/> changes.
    /// </summary>
    public static event Action<MacWindowMaximizeEffect, int>? MaximizeEffectChanged;

    /// <summary>
    /// Raised whenever <see cref="Language"/> changes via <see cref="MacConfig"/> or <see cref="MacLocalization.Current"/>.
    /// </summary>
    public static event Action<string>? LanguageChanged;

    /// <summary>
    /// Raised whenever the global OS window <see cref="Backdrop"/> material changes.
    /// </summary>
    public static event Action<MacWindowBackdropType>? BackdropChanged;

    /// <summary>
    /// Raised whenever the global <see cref="ReduceMotion"/> accessibility preference changes.
    /// </summary>
    public static event Action<bool>? ReduceMotionChanged;

    /// <summary>
    /// Raised whenever <see cref="DefaultPageTransition"/> or <see cref="PageTransitionDurationSeconds"/> changes.
    /// </summary>
    public static event Action<MacPageTransitionKind, double>? PageTransitionChanged;

    /// <summary>
    /// Raised whenever the global <see cref="PerformanceMode"/> profile changes.
    /// </summary>
    public static event Action<MacPerformanceMode>? PerformanceModeChanged;

    /// <summary>
    /// Raised whenever <see cref="FrameRateMode"/> or <see cref="TargetFps"/> changes.
    /// </summary>
    public static event Action<MacFrameRateLimitMode, int>? FrameRatePolicyChanged;

    /// <summary>
    /// Raised whenever a host display DPI scale change is reported via <see cref="NotifyDpiScaleChanged(float, float)"/>.
    /// Parameters are <c>(oldDpiScale, newDpiScale)</c>.
    /// </summary>
    public static event Action<float, float>? DpiScaleChanged;

    /// <summary>
    /// Gets or sets the active global <see cref="MacTheme"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when attempting to set a <see langword="null"/> theme.</exception>
    public static MacTheme Theme
    {
        get
        {
            lock (Sync)
                return _theme;
        }
        set => SetTheme(value);
    }

    /// <summary>
    /// Gets or sets the active appearance brightness mode (<see cref="MacThemeMode.Light"/> or <see cref="MacThemeMode.Dark"/>).
    /// </summary>
    public static MacThemeMode ThemeMode
    {
        get => Theme.Mode;
        set => SetDarkMode(value == MacThemeMode.Dark);
    }

    /// <summary>
    /// Gets or sets a value indicating whether Dark Mode is currently active.
    /// </summary>
    public static bool IsDark
    {
        get => Theme.IsDark;
        set => SetDarkMode(value);
    }

    /// <summary>
    /// Gets or sets the active macOS visual aesthetic generation (<see cref="MacVisualStyle.Classic"/> or <see cref="MacVisualStyle.LiquidGlass"/>).
    /// </summary>
    public static MacVisualStyle VisualStyle
    {
        get => Theme.Style;
        set => SetVisualStyle(value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether macOS 26 Tahoe Liquid Glass styling is active.
    /// </summary>
    public static bool IsLiquidGlass
    {
        get => Theme.IsLiquidGlass;
        set => SetVisualStyle(value ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
    }

    /// <summary>
    /// Gets or sets the active Apple system accent color.
    /// </summary>
    public static MacAccentColor Accent
    {
        get => Theme.Accent;
        set => SetAccent(value);
    }

    /// <summary>
    /// Gets or sets the active BCP-47 language code, synchronized directly with <see cref="MacLocalization.Current"/>.
    /// </summary>
    public static string Language
    {
        get => MacLocalization.Current.CurrentLanguage;
        set => MacLocalization.Current.CurrentLanguage = value;
    }

    /// <summary>
    /// Gets or sets whether framework animations are enabled globally (default <see langword="true"/>).
    /// </summary>
    public static bool AnimationEnabled
    {
        get
        {
            lock (Sync)
                return _animationEnabled;
        }
        set
        {
            lock (Sync)
                _animationEnabled = value;
        }
    }

    /// <summary>
    /// Gets or sets whether reduced-motion accessibility mode is enabled globally (default <see langword="false"/>).
    /// When <see langword="true"/>, page transitions, tab transitions, overlay animations, popup pop-ins,
    /// and theme switch veils snap immediately without motion.
    /// </summary>
    public static bool ReduceMotion
    {
        get
        {
            lock (Sync)
                return _reduceMotion;
        }
        set
        {
            bool changed;
            lock (Sync)
            {
                changed = _reduceMotion != value;
                _reduceMotion = value;
            }

            if (changed)
                InvokeOnUiOrDirect(() => ReduceMotionChanged?.Invoke(value));
        }
    }

    /// <summary>
    /// Gets or sets the default page transition style used by transition containers configured to follow global settings
    /// (default <see cref="MacPageTransitionKind.SlideVertical"/>).
    /// </summary>
    public static MacPageTransitionKind DefaultPageTransition
    {
        get
        {
            lock (Sync)
                return _defaultPageTransition;
        }
        set => SetPageTransition(value);
    }

    /// <summary>
    /// Gets or sets the default page transition duration in seconds (clamped to <c>[0.06 .. 1.5]</c>, default <c>0.28</c>).
    /// </summary>
    public static double PageTransitionDurationSeconds
    {
        get
        {
            lock (Sync)
                return _pageTransitionDurationSeconds;
        }
        set => SetPageTransition(DefaultPageTransition, value);
    }

    /// <summary>
    /// Gets or sets whether window theme changes (Light/Dark or Classic/Liquid Glass) play a smooth fading veil
    /// transition (default <see langword="true"/>).
    /// </summary>
    public static bool EnableThemeTransition
    {
        get
        {
            lock (Sync)
                return _enableThemeTransition;
        }
        set
        {
            lock (Sync)
                _enableThemeTransition = value;
        }
    }

    /// <summary>
    /// Gets or sets whether desktop windows default to retained on-demand rendering (default <see langword="true"/>).
    /// </summary>
    public static bool RenderOnDemand
    {
        get
        {
            lock (Sync)
                return _renderOnDemand;
        }
        set
        {
            lock (Sync)
                _renderOnDemand = value;
        }
    }

    /// <summary>
    /// Gets or sets whether attached windows automatically switch between Light and Dark mode
    /// when the host operating system appearance changes (default <see langword="false"/>).
    /// </summary>
    public static bool FollowSystemTheme
    {
        get
        {
            lock (Sync)
                return _followSystemTheme;
        }
        set
        {
            lock (Sync)
                _followSystemTheme = value;

            if (value)
            {
                InvokeOnUiOrDirect(() =>
                {
                    List<WindowBindingSnapshot> targets;
                    lock (Sync)
                    {
                        if (!_followSystemTheme)
                            return;
                        targets = SnapshotLiveWindowsLocked();
                    }

                    SyncSystemThemeFromWindows(targets);
                });
            }
        }
    }

    /// <summary>
    /// Gets or sets the global OS-level translucent window backdrop material (e.g. Mica/Acrylic)
    /// synchronized across all attached windows (default <see cref="MacWindowBackdropType.None"/>).
    /// </summary>
    public static MacWindowBackdropType Backdrop
    {
        get
        {
            lock (Sync)
                return _backdrop;
        }
        set => SetBackdrop(value);
    }

    /// <summary>
    /// Gets or sets the animated window minimize/restore transition effect applied to attached windows.
    /// </summary>
    public static MacWindowMinimizeEffect MinimizeEffect
    {
        get
        {
            lock (Sync)
                return _minimizeEffect;
        }
        set => SetMinimizeEffect(value);
    }

    /// <summary>
    /// Gets or sets the window minimize/restore transition duration in milliseconds (clamped to <c>[80 .. 2000]</c>).
    /// </summary>
    public static int MinimizeDurationMs
    {
        get
        {
            lock (Sync)
                return _minimizeDurationMs;
        }
        set => SetMinimizeEffect(MinimizeEffect, value);
    }

    /// <summary>
    /// Gets or sets the animated window maximize/fullscreen/restore transition effect applied to attached windows
    /// (default <see cref="MacWindowMaximizeEffect.SmoothMorph"/>).
    /// </summary>
    public static MacWindowMaximizeEffect MaximizeEffect
    {
        get
        {
            lock (Sync)
                return _maximizeEffect;
        }
        set => SetMaximizeEffect(value);
    }

    /// <summary>
    /// Gets or sets the window maximize/restore transition duration in milliseconds (clamped to <c>[80 .. 2000]</c>).
    /// </summary>
    public static int MaximizeDurationMs
    {
        get
        {
            lock (Sync)
                return _maximizeDurationMs;
        }
        set => SetMaximizeEffect(MaximizeEffect, value);
    }

    /// <summary>
    /// Gets or sets the global GPU/CPU performance-vs-fidelity profile synchronized across all attached windows
    /// (default <see cref="MacPerformanceMode.Balanced"/>).
    /// </summary>
    public static MacPerformanceMode PerformanceMode
    {
        get
        {
            lock (Sync)
                return _performanceMode;
        }
        set => SetPerformanceMode(value);
    }

    /// <summary>
    /// Gets or sets the active animation frame-rate limit mode synchronized across all attached windows
    /// (default <see cref="MacFrameRateLimitMode.AutoVSync"/>).
    /// </summary>
    public static MacFrameRateLimitMode FrameRateMode
    {
        get
        {
            lock (Sync)
                return _frameRateMode;
        }
        set
        {
            int currentTargetFps;
            lock (Sync)
                currentTargetFps = _targetFps;
            SetFrameRateLimit(value, currentTargetFps);
        }
    }

    /// <summary>
    /// Gets or sets the custom target FPS cap (<c>0</c> = auto display refresh).
    /// Setting a positive value normalizes via <see cref="MacPerformancePolicy.NormalizeTargetFps(int)"/>
    /// and switches <see cref="FrameRateMode"/> to <see cref="MacFrameRateLimitMode.FixedCap"/>;
    /// setting <c>&lt;= 0</c> resets to <c>0</c> and switches <see cref="MacFrameRateLimitMode.FixedCap"/>
    /// back to <see cref="MacFrameRateLimitMode.AutoVSync"/>.
    /// </summary>
    public static int TargetFps
    {
        get
        {
            lock (Sync)
                return _targetFps;
        }
        set
        {
            int normalized = MacPerformancePolicy.NormalizeTargetFps(value);
            MacFrameRateLimitMode nextMode;
            lock (Sync)
            {
                nextMode = normalized > 0
                    ? MacFrameRateLimitMode.FixedCap
                    : (_frameRateMode == MacFrameRateLimitMode.FixedCap
                        ? MacFrameRateLimitMode.AutoVSync
                        : _frameRateMode);
            }

            SetFrameRateLimit(nextMode, normalized);
        }
    }

    /// <summary>
    /// Gets or sets whether active animation frame rate is completely unlocked
    /// (<see cref="MacFrameRateLimitMode.Unlimited"/> with VSync disabled).
    /// </summary>
    public static bool UnlockFrameRate
    {
        get => FrameRateMode == MacFrameRateLimitMode.Unlimited;
        set
        {
            int currentTargetFps = TargetFps;
            SetFrameRateLimit(
                value
                    ? MacFrameRateLimitMode.Unlimited
                    : (currentTargetFps > 0 ? MacFrameRateLimitMode.FixedCap : MacFrameRateLimitMode.AutoVSync),
                currentTargetFps);
        }
    }

    /// <summary>
    /// Gets the number of currently live attached windows managed by <see cref="MacConfig"/>.
    /// </summary>
    public static int AttachedWindowCount
    {
        get
        {
            lock (Sync)
            {
                PruneDeadEntriesLocked();
                return AttachedWindows.Count;
            }
        }
    }

    /// <summary>
    /// Toggles cleanly between Simplified Chinese (<c>zh-CN</c>) and English (<c>en-US</c>).
    /// </summary>
    public static void ToggleLanguage()
    {
        MacLocalization.Current.ToggleChineseEnglish();
    }

    /// <summary>
    /// Applies a new global <see cref="MacTheme"/> and synchronizes all attached windows.
    /// </summary>
    /// <param name="theme">The theme instance to apply globally.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="theme"/> is <see langword="null"/>.</exception>
    public static void SetTheme(MacTheme theme)
    {
        if (theme == null)
            throw new ArgumentNullException(nameof(theme));

        bool changed;
        lock (Sync)
        {
            changed = !ThemesEquivalent(_theme, theme);
            _theme = theme;
        }

        if (!changed)
            return;

        InvokeOnUiOrDirect(() =>
        {
            List<WindowBindingSnapshot> targets;
            MacTheme effectiveTheme;
            lock (Sync)
            {
                effectiveTheme = _theme;
                targets = SnapshotLiveWindowsLocked();
            }

            for (int i = 0; i < targets.Count; i++)
            {
                WindowBindingSnapshot target = targets[i];
                target.Root.Theme = effectiveTheme;
                if (target.Window != null)
                    MacApp.TrySyncDarkTitleBar(target.Window, effectiveTheme.IsDark);
            }

            ThemeChanged?.Invoke(theme);
        });
    }

    /// <summary>
    /// Creates and applies a global theme from the specified mode, visual style, and accent color.
    /// </summary>
    /// <param name="mode">Brightness appearance mode (<see cref="MacThemeMode.Light"/> or <see cref="MacThemeMode.Dark"/>).</param>
    /// <param name="style">Visual aesthetic generation (<see cref="MacVisualStyle.Classic"/> or <see cref="MacVisualStyle.LiquidGlass"/>).</param>
    /// <param name="accent">Apple system accent color.</param>
    public static void SetTheme(
        MacThemeMode mode,
        MacVisualStyle style = MacVisualStyle.LiquidGlass,
        MacAccentColor accent = MacAccentColor.Blue)
    {
        SetTheme(MacTheme.Create(mode, style, accent));
    }

    /// <summary>
    /// Switches between Light and Dark mode while preserving the active visual style and accent color.
    /// </summary>
    /// <param name="isDark"><see langword="true"/> to activate Dark Mode; <see langword="false"/> for Light Mode.</param>
    public static void SetDarkMode(bool isDark)
    {
        MacTheme current = Theme;
        MacThemeMode targetMode = isDark ? MacThemeMode.Dark : MacThemeMode.Light;
        if (current.Mode == targetMode)
            return;

        SetTheme(current.WithMode(targetMode));
    }

    /// <summary>
    /// Toggles between Light Mode and Dark Mode.
    /// </summary>
    public static void ToggleDarkMode()
    {
        SetDarkMode(!IsDark);
    }

    /// <summary>
    /// Switches between Classic Sequoia and Liquid Glass visual styles while preserving mode and accent color.
    /// </summary>
    /// <param name="style">The target visual aesthetic generation to apply.</param>
    public static void SetVisualStyle(MacVisualStyle style)
    {
        MacTheme current = Theme;
        if (current.Style == style)
            return;

        SetTheme(current.WithStyle(style));
    }

    /// <summary>
    /// Toggles between <see cref="MacVisualStyle.LiquidGlass"/> and <see cref="MacVisualStyle.Classic"/>.
    /// </summary>
    public static void ToggleLiquidGlass()
    {
        MacVisualStyle next = VisualStyle == MacVisualStyle.LiquidGlass
            ? MacVisualStyle.Classic
            : MacVisualStyle.LiquidGlass;
        SetVisualStyle(next);
    }

    /// <summary>
    /// Updates the global Apple system accent color while preserving mode and visual style.
    /// </summary>
    /// <param name="accent">The system accent color to apply globally.</param>
    public static void SetAccent(MacAccentColor accent)
    {
        MacTheme current = Theme;
        if (current.Accent == accent)
            return;

        SetTheme(current.WithAccent(accent));
    }

    /// <summary>
    /// Updates the global minimize/restore transition effect and optional duration,
    /// synchronizing all attached <see cref="IPlatformWindow"/> instances.
    /// </summary>
    /// <param name="effect">Minimize/restore transition effect to apply.</param>
    /// <param name="durationMs">Optional duration in milliseconds (clamped to <c>[80 .. 2000]</c>); when <see langword="null"/>, preserves the current duration.</param>
    public static void SetMinimizeEffect(MacWindowMinimizeEffect effect, int? durationMs = null)
    {
        int resolvedDuration;
        bool changed;

        lock (Sync)
        {
            resolvedDuration = durationMs.HasValue
                ? MathHelper.Clamp(durationMs.Value, MinMinimizeDurationMs, MaxMinimizeDurationMs)
                : _minimizeDurationMs;

            changed = _minimizeEffect != effect || _minimizeDurationMs != resolvedDuration;
            _minimizeEffect = effect;
            _minimizeDurationMs = resolvedDuration;
        }

        if (!changed)
            return;

        InvokeOnUiOrDirect(() =>
        {
            List<WindowBindingSnapshot> targets;
            MacWindowMinimizeEffect effectiveEffect;
            int effectiveDuration;
            lock (Sync)
            {
                effectiveEffect = _minimizeEffect;
                effectiveDuration = _minimizeDurationMs;
                targets = SnapshotLiveWindowsLocked();
            }

            for (int i = 0; i < targets.Count; i++)
            {
                IPlatformWindow? win = targets[i].Window;
                if (win != null)
                {
                    win.MinimizeEffect = effectiveEffect;
                    win.MinimizeEffectDurationMs = effectiveDuration;
                }
            }

            MinimizeEffectChanged?.Invoke(effect, resolvedDuration);
        });
    }

    /// <summary>
    /// Updates the global maximize/fullscreen/restore transition effect and optional duration,
    /// synchronizing all attached <see cref="IPlatformWindow"/> instances.
    /// </summary>
    /// <param name="effect">Maximize/fullscreen/restore transition effect to apply.</param>
    /// <param name="durationMs">Optional duration in milliseconds (clamped to <c>[80 .. 2000]</c>); when <see langword="null"/>, preserves the current duration.</param>
    public static void SetMaximizeEffect(MacWindowMaximizeEffect effect, int? durationMs = null)
    {
        int resolvedDuration;
        bool changed;

        lock (Sync)
        {
            resolvedDuration = durationMs.HasValue
                ? MathHelper.Clamp(durationMs.Value, MinMinimizeDurationMs, MaxMinimizeDurationMs)
                : _maximizeDurationMs;

            changed = _maximizeEffect != effect || _maximizeDurationMs != resolvedDuration;
            _maximizeEffect = effect;
            _maximizeDurationMs = resolvedDuration;
        }

        if (!changed)
            return;

        InvokeOnUiOrDirect(() =>
        {
            List<WindowBindingSnapshot> targets;
            MacWindowMaximizeEffect effectiveEffect;
            int effectiveDuration;
            lock (Sync)
            {
                effectiveEffect = _maximizeEffect;
                effectiveDuration = _maximizeDurationMs;
                targets = SnapshotLiveWindowsLocked();
            }

            for (int i = 0; i < targets.Count; i++)
            {
                IPlatformWindow? win = targets[i].Window;
                if (win != null)
                {
                    win.MaximizeEffect = effectiveEffect;
                    win.MaximizeEffectDurationMs = effectiveDuration;
                }
            }

            MaximizeEffectChanged?.Invoke(effect, resolvedDuration);
        });
    }

    /// <summary>
    /// Updates the global default page transition kind and optional duration in seconds
    /// (clamped to <c>[0.06 .. 1.5]</c>), raising <see cref="PageTransitionChanged"/> when modified.
    /// </summary>
    /// <param name="kind">Default page transition style.</param>
    /// <param name="durationSeconds">Optional duration in seconds (clamped to <c>[0.06 .. 1.5]</c>; non-finite values fall back to <c>0.28</c>).</param>
    public static void SetPageTransition(MacPageTransitionKind kind, double? durationSeconds = null)
    {
        double resolvedDuration;
        bool changed;

        lock (Sync)
        {
            double rawDuration = durationSeconds ?? _pageTransitionDurationSeconds;
            resolvedDuration = double.IsNaN(rawDuration) || double.IsInfinity(rawDuration)
                ? DefaultPageTransitionDurationSeconds
                : MathHelper.Clamp(rawDuration, MinPageTransitionDurationSeconds, MaxPageTransitionDurationSeconds);

            changed = _defaultPageTransition != kind ||
                      !MathHelper.Approximately(_pageTransitionDurationSeconds, resolvedDuration);
            _defaultPageTransition = kind;
            _pageTransitionDurationSeconds = resolvedDuration;
        }

        if (!changed)
            return;

        InvokeOnUiOrDirect(() => PageTransitionChanged?.Invoke(kind, resolvedDuration));
    }

    /// <summary>
    /// Updates the global OS translucent window backdrop material and synchronizes all attached windows.
    /// </summary>
    /// <param name="backdrop">The OS-level backdrop material to apply.</param>
    public static void SetBackdrop(MacWindowBackdropType backdrop)
    {
        bool changed;

        lock (Sync)
        {
            changed = _backdrop != backdrop;
            _backdrop = backdrop;
        }

        if (!changed)
            return;

        InvokeOnUiOrDirect(() =>
        {
            List<WindowBindingSnapshot> targets;
            MacWindowBackdropType effectiveBackdrop;
            lock (Sync)
            {
                effectiveBackdrop = _backdrop;
                targets = SnapshotLiveWindowsLocked();
            }

            for (int i = 0; i < targets.Count; i++)
            {
                WindowBindingSnapshot target = targets[i];
                target.Root.SetBackdrop(effectiveBackdrop);
                if (target.Window != null && !ReferenceEquals(target.Root.AttachedWindow, target.Window))
                    target.Window.SetBackdrop(effectiveBackdrop);
            }

            BackdropChanged?.Invoke(backdrop);
        });
    }

    /// <summary>
    /// Updates the global <see cref="MacPerformanceMode"/> profile, synchronizes all attached windows
    /// implementing <see cref="IPerformanceWindowCapability"/>, and triggers a full repaint of each window root.
    /// </summary>
    /// <param name="mode">The performance-vs-fidelity profile to apply globally.</param>
    public static void SetPerformanceMode(MacPerformanceMode mode)
    {
        bool changed;

        lock (Sync)
        {
            changed = _performanceMode != mode;
            _performanceMode = mode;
        }

        if (!changed)
            return;

        InvokeOnUiOrDirect(() =>
        {
            List<WindowBindingSnapshot> targets;
            MacPerformanceMode effectiveMode;
            lock (Sync)
            {
                effectiveMode = _performanceMode;
                targets = SnapshotLiveWindowsLocked();
            }

            for (int i = 0; i < targets.Count; i++)
            {
                WindowBindingSnapshot target = targets[i];
                if (target.Window is IPerformanceWindowCapability perfWin)
                    perfWin.ApplyPerformanceMode(effectiveMode);
                if (target.Root.AttachedWindow is IPerformanceWindowCapability rootPerfWin &&
                    !ReferenceEquals(rootPerfWin, target.Window))
                {
                    rootPerfWin.ApplyPerformanceMode(effectiveMode);
                }

                target.Root.InvalidateVisual(null);
            }

            PerformanceModeChanged?.Invoke(mode);
        });
    }

    /// <summary>
    /// Updates the global animation frame-rate limit mode and optional explicit target FPS cap
    /// (<c>0</c> = auto display refresh), synchronizing all attached windows implementing
    /// <see cref="IPerformanceWindowCapability"/>.
    /// </summary>
    /// <param name="mode">The animation frame-rate limit mode to apply.</param>
    /// <param name="targetFps">Optional explicit FPS cap (<c>0</c> for automatic display refresh; positive values are normalized via <see cref="MacPerformancePolicy.NormalizeTargetFps(int)"/>).</param>
    public static void SetFrameRateLimit(MacFrameRateLimitMode mode, int targetFps = 0)
    {
        int normalizedFps = MacPerformancePolicy.NormalizeTargetFps(targetFps);
        bool changed;

        lock (Sync)
        {
            changed = _frameRateMode != mode || _targetFps != normalizedFps;
            _frameRateMode = mode;
            _targetFps = normalizedFps;
        }

        if (!changed)
            return;

        InvokeOnUiOrDirect(() =>
        {
            List<WindowBindingSnapshot> targets;
            MacFrameRateLimitMode effectiveMode;
            int effectiveFps;
            lock (Sync)
            {
                effectiveMode = _frameRateMode;
                effectiveFps = _targetFps;
                targets = SnapshotLiveWindowsLocked();
            }

            for (int i = 0; i < targets.Count; i++)
            {
                WindowBindingSnapshot target = targets[i];
                if (target.Window is IPerformanceWindowCapability perfWin)
                    perfWin.ApplyFrameRatePolicy(effectiveMode, effectiveFps);
                if (target.Root.AttachedWindow is IPerformanceWindowCapability rootPerfWin &&
                    !ReferenceEquals(rootPerfWin, target.Window))
                {
                    rootPerfWin.ApplyFrameRatePolicy(effectiveMode, effectiveFps);
                }
            }

            FrameRatePolicyChanged?.Invoke(mode, normalizedFps);
        });
    }

    /// <summary>
    /// Attaches a <see cref="MacWindowRoot"/> (and optional native <see cref="IPlatformWindow"/>) so that
    /// future <see cref="MacConfig"/> theme, language, backdrop, transition, and performance updates synchronize automatically.
    /// Uses weak references internally and detaches deterministically when the returned handle is disposed.
    /// </summary>
    /// <param name="root">The window visual tree root to synchronize.</param>
    /// <param name="platformWindow">Optional native platform window associated with <paramref name="root"/>.</param>
    /// <returns>An <see cref="IDisposable"/> attachment handle that detaches the window when disposed.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is <see langword="null"/>.</exception>
    public static IDisposable AttachWindow(MacWindowRoot root, IPlatformWindow? platformWindow = null)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));

        int id;
        lock (Sync)
        {
            PruneDeadEntriesLocked();
            id = ++_nextAttachmentId;
            AttachedWindows.Add(new AttachedWindowEntry(id, root, platformWindow));
        }

        InvokeOnUiOrDirect(() =>
        {
            MacTheme currentTheme;
            MacWindowMinimizeEffect currentEffect;
            MacWindowMaximizeEffect currentMaxEffect;
            MacWindowBackdropType currentBackdrop;
            MacPerformanceMode currentPerformanceMode;
            MacFrameRateLimitMode currentFrameRateMode;
            int currentTargetFps;
            int currentDuration;
            int currentMaxDuration;
            bool followSystemTheme;

            lock (Sync)
            {
                if (!IsWindowAttachedLocked(id))
                    return;

                currentTheme = _theme;
                currentEffect = _minimizeEffect;
                currentMaxEffect = _maximizeEffect;
                currentBackdrop = _backdrop;
                currentPerformanceMode = _performanceMode;
                currentFrameRateMode = _frameRateMode;
                currentTargetFps = _targetFps;
                currentDuration = _minimizeDurationMs;
                currentMaxDuration = _maximizeDurationMs;
                followSystemTheme = _followSystemTheme;
            }

            if (followSystemTheme)
            {
                IPlatformWindow? candidate = platformWindow ?? root.AttachedWindow;
                if (candidate is IAdvancedWindowCapability adv)
                {
                    try
                    {
                        MacThemeMode systemMode = adv.QueryCurrentSystemThemeMode();
                        SetDarkMode(systemMode == MacThemeMode.Dark);
                        currentTheme = Theme;
                    }
                    catch
                    {
                        // Best-effort startup system theme detection
                    }
                }
            }

            root.Theme = currentTheme;
            if (currentBackdrop != MacWindowBackdropType.None)
                root.SetBackdrop(currentBackdrop);
            if (platformWindow != null)
            {
                platformWindow.MinimizeEffect = currentEffect;
                platformWindow.MinimizeEffectDurationMs = currentDuration;
                platformWindow.MaximizeEffect = currentMaxEffect;
                platformWindow.MaximizeEffectDurationMs = currentMaxDuration;
                if (currentBackdrop != MacWindowBackdropType.None && !ReferenceEquals(root.AttachedWindow, platformWindow))
                    platformWindow.SetBackdrop(currentBackdrop);
                if (platformWindow is IPerformanceWindowCapability perfWin)
                {
                    perfWin.ApplyPerformanceMode(currentPerformanceMode);
                    perfWin.ApplyFrameRatePolicy(currentFrameRateMode, currentTargetFps);
                }
                MacApp.TrySyncDarkTitleBar(platformWindow, currentTheme.IsDark);
            }
            else if (root.AttachedWindow is IPerformanceWindowCapability rootPerfWin)
            {
                rootPerfWin.ApplyPerformanceMode(currentPerformanceMode);
                rootPerfWin.ApplyFrameRatePolicy(currentFrameRateMode, currentTargetFps);
            }
        });

        return new WindowAttachmentHandle(id);
    }

    /// <summary>
    /// Gets or sets whether optical edge refraction and dispersion effects are enabled for Liquid Glass surfaces
    /// (default <see langword="true"/>). Updating this property invalidates all attached windows.
    /// </summary>
    public static bool LiquidGlassRefractionEnabled
    {
        get
        {
            lock (Sync)
                return _liquidGlassRefractionEnabled;
        }
        set
        {
            bool changed;
            lock (Sync)
            {
                changed = _liquidGlassRefractionEnabled != value;
                _liquidGlassRefractionEnabled = value;
            }

            if (changed)
                InvalidateAttachedWindows();
        }
    }

    /// <summary>
    /// Gets or sets the optical refraction strength for Liquid Glass surfaces (clamped to <c>[0 .. 1]</c>,
    /// default <c>0.35</c>). Non-finite values (<see cref="float.NaN"/> or infinity) are ignored.
    /// Updating this property invalidates all attached windows.
    /// </summary>
    public static float LiquidGlassRefractionStrength
    {
        get
        {
            lock (Sync)
                return _liquidGlassRefractionStrength;
        }
        set
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return;

            float clamped = MathHelper.Clamp(value, 0f, 1f);
            bool changed;
            lock (Sync)
            {
                changed = !MathHelper.Approximately(_liquidGlassRefractionStrength, clamped);
                _liquidGlassRefractionStrength = clamped;
            }

            if (changed)
                InvalidateAttachedWindows();
        }
    }

    /// <summary>
    /// Gets or sets the preferred LCD subpixel geometry hint used for text anti-aliasing on opaque surfaces
    /// (default <see cref="MacSubpixelGeometry.Auto"/>). Updating this property invalidates all attached windows.
    /// </summary>
    public static MacSubpixelGeometry PreferredSubpixelGeometry
    {
        get
        {
            lock (Sync)
                return _preferredSubpixelGeometry;
        }
        set
        {
            bool changed;
            lock (Sync)
            {
                changed = _preferredSubpixelGeometry != value;
                _preferredSubpixelGeometry = value;
            }

            if (changed)
                InvalidateAttachedWindows();
        }
    }

    /// <summary>
    /// Broadcasts a dynamic display DPI scale change notification to <see cref="DpiScaleChanged"/> subscribers.
    /// Non-finite values, values <c>&lt;= 0</c>, and deltas <c>&lt; 0.01</c> are ignored.
    /// </summary>
    /// <param name="oldDpiScale">Previous display DPI scale factor (for example, <c>1.0f</c>).</param>
    /// <param name="newDpiScale">New display DPI scale factor (for example, <c>1.5f</c> or <c>2.0f</c>).</param>
    public static void NotifyDpiScaleChanged(float oldDpiScale, float newDpiScale)
    {
        if (float.IsNaN(oldDpiScale) || float.IsInfinity(oldDpiScale) ||
            float.IsNaN(newDpiScale) || float.IsInfinity(newDpiScale) ||
            oldDpiScale <= 0f || newDpiScale <= 0f ||
            Math.Abs(newDpiScale - oldDpiScale) < MinDpiScaleChangeDelta - 1e-7f)
        {
            return;
        }

        if (DpiScaleChanged == null)
            return;

        InvokeOnUiOrDirect(() =>
        {
            Action<float, float>? snapshot = DpiScaleChanged;
            if (snapshot == null)
                return;

            Delegate[] handlers = snapshot.GetInvocationList();
            for (int i = 0; i < handlers.Length; i++)
            {
                if (handlers[i] is Action<float, float> handler)
                {
                    try
                    {
                        handler(oldDpiScale, newDpiScale);
                    }
                    catch
                    {
                        // Isolate subscriber exceptions so remaining handlers still receive DPI updates.
                    }
                }
            }
        });
    }

    /// <summary>
    /// Gets or sets the global text anti-aliasing and HiDPI sharpness mode (e.g. ClearTypeGridFit).
    /// Updating this property invalidates all attached windows immediately.
    /// </summary>
    public static MacTextRenderingMode TextRenderingMode
    {
        get => MacTextMetrics.TextRenderingMode;
        set => SetTextRenderingMode(value);
    }

    /// <summary>
    /// Updates the global text rendering mode and repaints all attached windows.
    /// </summary>
    /// <param name="mode">The text anti-aliasing and sharpness rendering mode to apply.</param>
    public static void SetTextRenderingMode(MacTextRenderingMode mode)
    {
        if (MacTextMetrics.TextRenderingMode == mode)
            return;

        MacTextMetrics.TextRenderingMode = mode;
        InvalidateAttachedWindows(invalidateMeasure: true);
    }

    /// <summary>
    /// Resets global configuration properties back to framework defaults
    /// (Light Classic Blue, English <c>en-US</c>, animations &amp; on-demand rendering enabled, no minimize warp effect)
    /// and synchronizes any attached windows.
    /// </summary>
    public static void ResetDefaults()
    {
        bool reduceMotionChanged;
        bool visualConfigChanged;
        lock (Sync)
        {
            _animationEnabled = true;
            _renderOnDemand = true;
            _followSystemTheme = false;
            _enableThemeTransition = true;
            reduceMotionChanged = _reduceMotion;
            _reduceMotion = false;
            visualConfigChanged =
                !_liquidGlassRefractionEnabled ||
                !MathHelper.Approximately(_liquidGlassRefractionStrength, DefaultLiquidGlassRefractionStrength) ||
                _preferredSubpixelGeometry != MacSubpixelGeometry.Auto;
            _liquidGlassRefractionEnabled = true;
            _liquidGlassRefractionStrength = DefaultLiquidGlassRefractionStrength;
            _preferredSubpixelGeometry = MacSubpixelGeometry.Auto;
        }

        if (reduceMotionChanged)
            InvokeOnUiOrDirect(() => ReduceMotionChanged?.Invoke(false));

        if (visualConfigChanged)
            InvalidateAttachedWindows();

        SetPageTransition(MacPageTransitionKind.SlideVertical, DefaultPageTransitionDurationSeconds);
        SetTheme(MacTheme.Light(MacVisualStyle.Classic, MacAccentColor.Blue));
        SetMinimizeEffect(MacWindowMinimizeEffect.None, DefaultMinimizeDurationMs);
        SetMaximizeEffect(MacWindowMaximizeEffect.SmoothMorph, DefaultMaximizeDurationMs);
        SetBackdrop(MacWindowBackdropType.None);
        SetPerformanceMode(MacPerformanceMode.Balanced);
        SetFrameRateLimit(MacFrameRateLimitMode.AutoVSync, 0);
        SetTextRenderingMode(MacTextRenderingMode.Auto);
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
    }

    /// <summary>
    /// Detaches all currently registered window bindings from global config synchronization.
    /// </summary>
    public static void DetachAllWindows()
    {
        lock (Sync)
        {
            AttachedWindows.Clear();
        }
    }

    private static void DetachWindow(int id)
    {
        lock (Sync)
        {
            for (int i = AttachedWindows.Count - 1; i >= 0; i--)
            {
                if (AttachedWindows[i].Id == id)
                {
                    AttachedWindows.RemoveAt(i);
                    break;
                }
            }
        }
    }

    private static void SyncSystemThemeFromWindows(List<WindowBindingSnapshot> targets)
    {
        for (int i = 0; i < targets.Count; i++)
        {
            IPlatformWindow? candidate = targets[i].Window ?? targets[i].Root.AttachedWindow;
            if (candidate is IAdvancedWindowCapability adv)
            {
                try
                {
                    MacThemeMode systemMode = adv.QueryCurrentSystemThemeMode();
                    SetDarkMode(systemMode == MacThemeMode.Dark);
                    return;
                }
                catch
                {
                    // Best-effort OS theme query
                }
            }
        }
    }

    private static void OnLocalizationLanguageChanged(string languageCode)
    {
        InvokeOnUiOrDirect(() =>
        {
            List<WindowBindingSnapshot> targets;
            lock (Sync)
                targets = SnapshotLiveWindowsLocked();

            for (int i = 0; i < targets.Count; i++)
            {
                targets[i].Root.InvalidateMeasure();
                targets[i].Root.InvalidateVisual();
            }

            LanguageChanged?.Invoke(languageCode);
        });
    }

    private static void InvalidateAttachedWindows(bool invalidateMeasure = false)
    {
        InvokeOnUiOrDirect(() =>
        {
            List<WindowBindingSnapshot> targets;
            lock (Sync)
                targets = SnapshotLiveWindowsLocked();

            for (int i = 0; i < targets.Count; i++)
            {
                WindowBindingSnapshot target = targets[i];
                if (invalidateMeasure)
                    target.Root.InvalidateMeasure();
                target.Root.InvalidateVisual(null);
                if (target.Window != null && !ReferenceEquals(target.Root.AttachedWindow, target.Window))
                    target.Window.Invalidate();
            }
        });
    }

    private static void InvokeOnUiOrDirect(Action action)
    {
        if (MacDispatcher.IsBound && !MacDispatcher.CheckAccess())
        {
            MacDispatcher.Post(action);
            return;
        }

        action();
    }

    private static bool IsWindowAttachedLocked(int id)
    {
        for (int i = 0; i < AttachedWindows.Count; i++)
        {
            if (AttachedWindows[i].Id == id)
                return true;
        }

        return false;
    }

    private static List<WindowBindingSnapshot> SnapshotLiveWindowsLocked()
    {
        var result = new List<WindowBindingSnapshot>(AttachedWindows.Count);
        for (int i = AttachedWindows.Count - 1; i >= 0; i--)
        {
            AttachedWindowEntry entry = AttachedWindows[i];
            if (!entry.RootRef.TryGetTarget(out MacWindowRoot? root) || root == null)
            {
                AttachedWindows.RemoveAt(i);
                continue;
            }

            IPlatformWindow? win = null;
            if (entry.WindowRef != null && entry.WindowRef.TryGetTarget(out IPlatformWindow? liveWin))
                win = liveWin;

            result.Add(new WindowBindingSnapshot(root, win));
        }

        result.Reverse();
        return result;
    }

    private static void PruneDeadEntriesLocked()
    {
        for (int i = AttachedWindows.Count - 1; i >= 0; i--)
        {
            if (!AttachedWindows[i].RootRef.TryGetTarget(out _))
                AttachedWindows.RemoveAt(i);
        }
    }

    private static bool ThemesEquivalent(MacTheme a, MacTheme b) =>
        a.Mode == b.Mode && a.Style == b.Style && a.Accent == b.Accent;

    private sealed class AttachedWindowEntry
    {
        public AttachedWindowEntry(int id, MacWindowRoot root, IPlatformWindow? window)
        {
            Id = id;
            RootRef = new WeakReference<MacWindowRoot>(root);
            WindowRef = window != null ? new WeakReference<IPlatformWindow>(window) : null;
        }

        public int Id { get; }
        public WeakReference<MacWindowRoot> RootRef { get; }
        public WeakReference<IPlatformWindow>? WindowRef { get; }
    }

    private readonly struct WindowBindingSnapshot
    {
        public WindowBindingSnapshot(MacWindowRoot root, IPlatformWindow? window)
        {
            Root = root;
            Window = window;
        }

        public MacWindowRoot Root { get; }
        public IPlatformWindow? Window { get; }
    }

    private sealed class WindowAttachmentHandle : IDisposable
    {
        private int _id;

        public WindowAttachmentHandle(int id)
        {
            _id = id;
        }

        public void Dispose()
        {
            int id = System.Threading.Interlocked.Exchange(ref _id, 0);
            if (id != 0)
                DetachWindow(id);
        }
    }
}
