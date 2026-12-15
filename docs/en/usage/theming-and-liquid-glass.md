# Theming, Liquid Glass, Animations & Localization

MacUI.Sharp (**V0.9-RC3 / `0.9.0-rc.3`**) ships an Apple HIG–inspired visual, styling, motion, performance, and localization system built specifically for **Windows (Win32)** and **Linux (X11 & Native Wayland)** across `.NET Framework 4.8` and `.NET 8`–`.NET 11`.

Everything covered in this guide—from runtime **Classic Sequoia / Liquid Glass** switching and **OKLCH custom brand themes** to **reflection-free scoped stylesheets**, **SkSL optical rim refraction**, **declarative keyframe storyboards**, **Genie & Scale window transitions**, **frame-rate unlocking**, and **JSON/CLDR localization**—is 100% compatible with IL trimming and `PublishAot=true`.

![Dark Mode Liquid Glass workbench rendered by MacUI.Sharp](/images/prostudio-dark.png)

---

## 1. Classic Sequoia vs. Liquid Glass & Light / Dark Switching

`MacTheme` is an immutable design-token container supporting two visual aesthetic generations—**Classic (macOS Sequoia)** and **Liquid Glass (macOS 26 Tahoe)**—in both **Light** and **Dark** modes across all 8 Apple system accent colors.

| Visual Dimension | `MacVisualStyle.Classic` (Sequoia) | `MacVisualStyle.LiquidGlass` (macOS 26 Tahoe) |
| :--- | :--- | :--- |
| **Window corner radius** (`WindowCornerRadius`) | `12pt` squircle | `18pt` large-curvature squircle |
| **Card corner radius** (`CardCornerRadius`) | `10pt` | `16pt` |
| **Control corner radius** (`ControlCornerRadius`) | `6pt` | `10pt` |
| **Surface depth & materials** | Subtle gradient chrome, restrained elevation shadows, crisp 1px separators | Multi-tier Gaussian backdrop blur (`SidebarGlass`, `CardGlass`, `OverlayGlass`), luminous `TopSpecularHighlight`, HiDPI etched micro-grain, and SkSL optical edge refraction |
| **Best suited for** | Dense engineering tools, enterprise data workspaces, forms | Creative studios, dashboards, modern translucent desktop apps |

```mermaid
flowchart LR
    Theme["MacTheme (Immutable)"] --> Mode["Appearance Mode<br/>Light / Dark"]
    Theme --> Style["Visual Style<br/>Classic / LiquidGlass"]
    Theme --> Accent["Accent Source<br/>8 System Colors or Custom Brand Seed"]
    Theme --> Overrides["Scoped Overrides<br/>WithFontFamily / WithFontScale / WithOverrides"]
    Accent --> Oklch["OKLCH Perceptual Math<br/>OklchColorMath"]
    Oklch --> Shades["Hover / Pressed / Light1 / Dark1 / Dark2"]
    Oklch --> Selection["ChromaCap Selection Highlight<br/>DeriveSelectionHighlight"]
    Oklch --> Contrast["3pt Focus Ring & WCAG-AA Foreground<br/>AccentForegroundColor (>= 4.5:1)"]
```

### Global Multi-Window Switching (`MacConfig`)

Use `MacConfig` to switch visual styles, Light/Dark appearance, or accent colors across every open window at once. Changes automatically synchronize to all attached `MacWindowRoot` and native `IPlatformWindow` instances (including Windows 11 DWM dark title bar hints) and play a subtle cross-fade veil unless `MacConfig.EnableThemeTransition` is disabled:

```csharp
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Theme;

// 1. Configure initial appearance at startup (NativeAOT-safe single-package entry point)
MacDesktopApp.Create()
    .UseTitle("Design Studio")
    .UseSize(1280, 800)
    .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
    .FollowSystemTheme(false) // Set true to track Windows / Linux OS Light/Dark changes
    .UseContent(root => BuildWorkspace(root))
    .Run();

// 2. Live runtime switching across all open windows via MacConfig
MacConfig.SetVisualStyle(MacVisualStyle.LiquidGlass); // or MacVisualStyle.Classic
MacConfig.SetDarkMode(true);                          // or MacConfig.ToggleDarkMode()
MacConfig.SetAccent(MacAccentColor.Purple);           // Blue, Purple, Pink, Red, Orange, Yellow, Green, Graphite

// Or replace the entire theme atomically
MacConfig.SetTheme(MacThemeMode.Light, MacVisualStyle.Classic, MacAccentColor.Orange);

// React to global theme updates
MacConfig.ThemeChanged += nextTheme =>
{
    Console.WriteLine($"Theme changed: {nextTheme.Mode} / {nextTheme.Style} / {nextTheme.Accent}");
};
```

### Immutable Derivations & Nested Theme Scopes

Because `MacTheme` is immutable, you can derive variants without side effects using `.WithMode(...)`, `.WithStyle(...)`, and `.WithAccent(...)`. Every `MacElement` also exposes `LocalTheme` (or the fluent `.WithTheme(...)` extension) and `EffectiveTheme`, allowing a single preview card or dark inspector pane to override the parent window's theme:

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

MacTheme previewTheme = MacTheme.Light()
    .WithMode(MacThemeMode.Dark)
    .WithStyle(MacVisualStyle.LiquidGlass)
    .WithAccent(MacAccentColor.Green);

var darkPreviewCard = new MacCard("Dark Liquid Glass Preview")
{
    Padding = new MacThickness(20f)
}.WithTheme(previewTheme);
```

---

## 2. Custom Brand Themes via OKLCH

Naive RGB or HSL lightness adjustments produce uneven contrast—a 50%-lightness yellow looks vastly brighter than a 50%-lightness blue, and highly saturated reds quickly wash out selection rows. MacUI.Sharp derives brand palettes in **OKLCH** (`MacUI.Sharp.Design.OklchColorMath`), implementing the full `sRGB ↔ Linear RGB ↔ LMS ↔ OKLab ↔ OKLCH` conversion with cross-TFM precision (`MathHelper.Cbrt` guarantees identical results on `.NET 4.8` and `.NET 8–11`).

### Key Capabilities

| API | Description |
| :--- | :--- |
| `MacTheme.CreateCustom(mode, style, customBrandAccent, fontFamily, fontScale, overrides)` | Builds an immutable theme from any `MacColor` brand seed with optional typography and `MacThemeOverrides`. |
| `MacTheme.CreateFromHex(mode, style, accentHex, fontFamily, fontScale)` | Shorthand factory accepting a hex brand color such as `"#00C2A8"`, `"#FF5A36"`, or `"#F5B700"`. |
| `theme.WithAccentColor(MacColor)` | Replaces the brand seed and perceptually re-derives `AccentHover`, `AccentPressed`, `AccentTint`, `AccentSelection`, `FocusRingColor`, `LinkColor`, and `AccentForegroundColor`. |
| `theme.WithFontFamily(fontFamily, monospaceFontFamily)` | Sets the UI font family across all 11 Apple HIG `MacTypography` roles plus the optional `MonospaceFontFamily`. |
| `theme.WithFontScale(float)` | Globally scales typography (`FontSize`, `LineHeight`, `LetterSpacing`), safely clamped to `[0.5, 3.0]`. |
| `theme.WithOverrides(MacThemeOverrides)` | Merges surface/text/border overrides (`WindowBackground`, `SurfaceBackground`, `CardBackground`, `PrimaryText`, `SecondaryText`, `BorderColor`), `CornerRadiusScale` (`[0.0, 3.0]`), and case-insensitive `CustomTokens`. |

### WCAG-AA Contrast Guarantee (`>= 4.5:1`) & ChromaCap

- **Guaranteed readable button & badge labels**: When creating a custom accent theme, `MacTheme` evaluates WCAG 2.1 relative luminance (`MacTheme.ComputeContrastRatio`) and selects `#FFFFFF`, near-black `#1C1C1E`, or deep ink `#050507` for `AccentForegroundColor` so foreground-on-accent contrast strictly meets or exceeds **4.5:1 (WCAG-AA)** across the entire sRGB gamut—including bright amber/yellow and mid-luminance teals.
- **ChromaCap selection highlights**: `OklchColorMath.DeriveSelectionHighlight` caps chroma on high-saturation brand colors (such as crimson or neon orange) so selected list rows remain legible, while preserving pure neutrality on low-chroma graphite palettes.

```csharp
using System.Collections.Generic;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. Create a brand theme directly from a hex color with custom typography
MacTheme tealGlass = MacTheme.CreateFromHex(
    mode: MacThemeMode.Dark,
    style: MacVisualStyle.LiquidGlass,
    accentHex: "#00C2A8",
    fontFamily: "Inter",
    fontScale: 1.08f);

double ratio = MacTheme.ComputeContrastRatio(tealGlass.AccentForegroundColor, tealGlass.AccentColor);
Console.WriteLine($"WCAG contrast: {ratio:0.00}:1 (HasCustomAccent={tealGlass.HasCustomAccent})");

// 2. Or compose from CreateCustom + fluent With* helpers + custom design tokens
MacTheme enterpriseTheme = MacTheme.CreateCustom(
        mode: MacThemeMode.Light,
        style: MacVisualStyle.Classic,
        customBrandAccent: MacColor.FromHex("#0F766E"))
    .WithFontFamily("Inter", monospaceFontFamily: "JetBrains Mono")
    .WithFontScale(1.1f)
    .WithOverrides(new MacThemeOverrides
    {
        WindowBackground = MacColor.FromHex("#FAFBFD"),
        CardBackground = MacColor.White,
        BorderColor = MacColor.FromHex("#D0D7DE"),
        CornerRadiusScale = 1.2f,
        CustomTokens = new Dictionary<string, MacColor>
        {
            ["brand.badge"] = MacColor.FromHex("#FF5A36"),
            ["brand.highlight"] = MacColor.FromHex("#14B8A6")
        }
    });

// Apply globally to every open window
MacConfig.SetTheme(enterpriseTheme);

// Resolve application-defined tokens (case-insensitive) inside custom controls or views
if (enterpriseTheme.TryGetToken("brand.badge", out MacColor badgeColor))
{
    Console.WriteLine($"Resolved brand badge token: {badgeColor}");
}
```

---

## 3. Scoped Styling (`MacStyle` & `MacStyleSheet`)

For reusable, CSS-like visual rules across a view or window without XAML parsers or runtime reflection, use **`MacStyle`** and **`MacStyleSheet`** (`MacUI.Sharp.Theme`) together with **`MacElement.Classes`**, **`WithClass`**, and **`WithStyleSheet`** (`MacUI.Sharp.Core`).

### Why It Is 100% Reflection-Free & NativeAOT-Safe

- Every property setter is a compiled C# delegate (`Action<MacElement>` or strongly typed `Action<TElement>`), so property names are checked at compile time and never rely on `PropertyInfo` reflection or dynamic string lookup.
- Subtree application (`MacStyleSheet.ApplyToSubtree`) uses an explicit iterative stack rather than recursion, preventing stack overflows even in deeply nested visual trees.
- Attaching new child elements (`OnAttachedToVisualTree`) or mutating classes (`AddClass`, `RemoveClass`, `ToggleClass`) automatically re-evaluates ancestor stylesheets in cascade order (outermost → innermost) and invalidates rendering.

### Selectors & Element API

| Selector / Member | Behavior |
| :--- | :--- |
| `MacStyle.ForClass("muted")` | Matches any `MacElement` carrying `"muted"` (ordinal case-insensitive). |
| `MacStyle.ForType<MacLabel>()` | Matches `MacLabel` and derived types (`matchDerivedTypes: false` restricts to exact runtime type). |
| `MacStyle.ForType<MacLabel>("primary")` | Matches `MacLabel` elements that also carry the `"primary"` class. |
| `element.Classes` | Read-only ordered list (`IReadOnlyList<string>`) of classes currently attached to the element. |
| `AddClass` / `RemoveClass` / `ToggleClass` / `HasClass` | Imperative class management on `MacElement`; automatically reapplies ancestor stylesheets. |
| `.WithClass("card-title", "primary")` | Fluent extension (`MacUI.Sharp.Core`) attaching one or more class names. |
| `.WithStyleSheet(sheet)` | Fluent extension (`MacUI.Sharp.Core`) assigning a scoped `MacStyleSheet` to any subtree root. |

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var styleSheet = new MacStyleSheet()
    .Add(MacStyle.ForType<MacLabel>()
        .Set<MacLabel>(l => l.FontSize = 14f))
    .Add(MacStyle.ForClass("primary")
        .Set(e => e.Opacity = 0.98f))
    .Add(MacStyle.ForType<MacLabel>("primary")
        .Set<MacLabel>(l => l.Color = MacColor.FromHex("#00C2A8")))
    .Add(MacStyle.ForClass("muted")
        .Set(e => e.Opacity = 0.45f));

var title = new MacLabel("Release Notes")
    .WithClass("primary", "header");

var subtitle = new MacLabel("Synced across Windows & Linux")
    .WithClass("muted");

// Assigning a scoped stylesheet immediately styles the panel and its entire subtree
var panel = new MacStackPanel(MacOrientation.Vertical, spacing: 8f)
    .AddRange(title, subtitle)
    .WithStyleSheet(styleSheet);

// Dynamic class toggles automatically cascade ancestor stylesheets and repaint
subtitle.ToggleClass("muted", enabled: false);
Console.WriteLine($"Active classes on title: {string.Join(", ", title.Classes)}");
```

---

## 4. Liquid Glass Refraction, Keyframe Storyboards & Window Transitions

### 4.1 SkSL Optical Refraction Rim (`SkiaLiquidGlassShader`)

Real curved glass does more than blur its backdrop—light refracts along the beveled perimeter. `SkiaMacCanvas.DrawBackdropBlur` integrates a lazily compiled SkSL `SKRuntimeEffect` shader (**`MacUI.Sharp.Skia.SkiaLiquidGlassShader`**) that renders an optical refraction rim around Liquid Glass surfaces:

- **Thin SDF inner bevel (`~2.5–5.8 DIPs`)**: Evaluates an exact rounded-rectangle signed distance field and analytical outward normals to produce a top-left studio key specular, a bottom-right accent-tinted internal bounce, and subtle red/blue grazing chromatic dispersion.
- **Zero interference with text**: Outputs strictly premultiplied RGBA whose alpha fades smoothly to `0` across the interior. On surfaces wider/taller than `24 DIPs`, Skia strokes only the clipped outer bevel band so interior pixels skip SkSL evaluation altogether.
- **Safe fallback**: If a restricted graphics driver does not support SkSL, compilation fails once cleanly (`SkiaLiquidGlassShader.IsAvailable == false`), records `SkiaLiquidGlassShader.CompileError`, and silently degrades to a no-op.

| Property | Type | Default | Notes |
| :--- | :---: | :---: | :--- |
| `MacConfig.LiquidGlassRefractionEnabled` | `bool` | `true` | Globally toggles Liquid Glass optical rim refraction and invalidates attached windows. |
| `MacConfig.LiquidGlassRefractionStrength` | `float` | `0.35f` | Clamped to `[0.0 .. 1.0]`; `NaN`/infinity ignored; `0f` disables refraction. |

```csharp
using MacUI.Sharp.Facades;
using MacUI.Sharp.Skia;

// Tune optical edge refraction globally (all open windows repaint automatically)
MacConfig.LiquidGlassRefractionEnabled = true;
MacConfig.LiquidGlassRefractionStrength = 0.50f;

// Optional diagnostic check on constrained virtual machines / remote desktops
if (!SkiaLiquidGlassShader.IsAvailable)
{
    Console.WriteLine($"SkSL refraction degraded cleanly: {SkiaLiquidGlassShader.CompileError}");
}
```

| Runtime Condition | Backdrop Blur & Grain | SkSL Optical Refraction Rim |
| :--- | :--- | :--- |
| **GPU + `HighQuality`** | `1.0x` full-res Gaussian blur + HiDPI grain | Enabled at configured `LiquidGlassRefractionStrength` |
| **GPU + `Balanced` (default)** | `0.5x` half-res cached blur + HiDPI grain | Enabled (perimeter bevel stroke only on large panels) |
| **CPU Software + `Balanced`** | Skips heavy multi-pass CPU blur; enhanced glass sheen + grain | Lightweight rim when SkSL is available; silent no-op otherwise |
| **Any backend + `PowerSaver`** | Skips Gaussian blur & grain; boosted frosted tint | **Automatically skipped** for minimum battery/GPU draw |

---

### 4.2 Keyframe Choreography (`MacStoryboard` & `MacPropertyAnimation<T>`)

Alongside RK4 spring physics (`SpringAnimation`), `MacUI.Sharp.Animation` provides a zero-reflection declarative timeline engine built around **`MacPropertyAnimation<T>`** and **`MacStoryboard`**:

- **Built-in NativeAOT-safe interpolators (`MacInterpolators`)**: Automatically resolved with zero reflection for `float`, `double`, `int`, `MacColor`, `MacPoint`, `MacSize`, `MacRect`, `MacThickness`, and `MacTransform2D` (preserving elastic overshoot while guarding against `NaN` / infinity). Custom value types can provide an `Interpolator` delegate.
- **Multi-stop keyframes (`MacKeyFrame<T>`)**: Add arbitrary normalized stops (`Progress ∈ [0..1]`) via `.AddKeyFrame(progress, value, MacEasingType)` or custom `Func<double, double>` easing curves (`Linear`, `EaseOutCubic`, `EaseInOutCubic`, `AppleDefault`, `AntdEase`, `AntdBall`, `AntdResilience`), plus `DelaySeconds`, `RepeatCount` (`<= 0` = infinite), and `AutoReverse`.
- **Parallel & Sequential orchestration**: `MacStoryboardMode.Parallel` advances every child together; `MacStoryboardMode.Sequential` chains children in order with exact frame-time overflow carry-over so multi-step timelines never drift.
- **Zero-CPU pause & `ReduceMotion` accessibility**: Calling `Pause()` immediately detaches from `AnimationClock` so idle windows sleep at 0% CPU. When **`MacConfig.ReduceMotion = true`** (or `MacConfig.AnimationEnabled = false`), `Begin()`, `Resume()`, and `Step()` immediately snap all animations to their final state, invoke every `Setter`, and fire `Completed`.

```csharp
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

var heroCard = new MacCard("Welcome") { Width = 340f, Opacity = 0f };
var windowRoot = new MacWindowRoot { Content = heroCard };

// 1. Multi-stop opacity keyframes
var fadeIn = new MacPropertyAnimation<float>
{
    DurationSeconds = 0.42,
    Setter = opacity => heroCard.Opacity = opacity
}
    .AddKeyFrame(0.0, 0f)
    .AddKeyFrame(0.65, 1.0f, MacEasingType.EaseOutCubic)
    .AddKeyFrame(1.0, 1.0f, MacEasingType.AppleDefault);

// 2. Smooth 2D transform slide-and-scale entrance
var liftUp = new MacPropertyAnimation<MacTransform2D>(
    from: new MacTransform2D(translateY: 18f, scaleX: 0.95f, scaleY: 0.95f),
    to: MacTransform2D.Identity,
    durationSeconds: 0.42,
    setter: transform => heroCard.RenderTransform = transform,
    easing: t => EasingCurves.Evaluate(t, MacEasingType.EaseOutCubic));

// 3. Parallel storyboard attached to the window's AnimationClock
var entrance = new MacStoryboard { Mode = MacStoryboardMode.Parallel }
    .Add(fadeIn)
    .Add(liftUp);

entrance.Completed += () => Console.WriteLine("Card entrance completed.");
entrance.Begin(windowRoot.AnimationClock);

// 4. Sequential storyboard with RepeatCount + AutoReverse
var statusDot = new MacLabel("●");
var sequence = new MacStoryboard { Mode = MacStoryboardMode.Sequential }
    .Add(new MacPropertyAnimation<float>(0.3f, 1.0f, durationSeconds: 0.30, v => statusDot.Opacity = v)
    {
        AutoReverse = true,
        RepeatCount = 2
    })
    .Add(new MacPropertyAnimation<MacColor>(
        from: MacColor.FromHex("#007AFF"),
        to: MacColor.FromHex("#34C759"),
        durationSeconds: 0.25,
        setter: c => statusDot.Color = c));

sequence.Begin(windowRoot.AnimationClock);

// Accessibility: snap all storyboards, page transitions, tabs, overlays, and theme veils immediately
MacConfig.ReduceMotion = true;

// Deterministic headless stepping without a clock:
// sequence.Begin(clock: null);
// sequence.Step(deltaSeconds: 0.016, reduceMotionOverride: false);
```

---

### 4.3 Window Minimize & Maximize Transitions (Genie, Scale & Dual-Snapshot Morphs)

MacUI.Sharp includes **6 minimize/restore effects (`MacWindowMinimizeEffect`)** and **6 maximize/fullscreen/restore effects (`MacWindowMaximizeEffect`)** in `MacUI.Sharp.Abstractions`, rendered smoothly via Skia triangle meshes (`MacGenieMeshCalculator`) and dual-snapshot cross-fade morphing (`MacWindowMaximizeCalculator`).

![Experimental Genie Effect two-phase S-curve mesh deformation](/images/genie-effect.png)

#### Minimize / Restore Effects (`MacWindowMinimizeEffect`)

| Enum Value | Visual Behavior |
| :--- | :--- |
| `None` *(default)* | Delegates directly to native Windows / Linux minimize behavior with zero overlay overhead. |
| `Genie` | Authentic 2-phase macOS Genie funnel: pinches window sides along C¹-continuous raised-cosine S-curves (`0.5 - 0.5 * cos(π * u)`) and slides cleanly into the bottom, top, left, or right taskbar/dock slot. |
| `Scale` | Smooth `EaseInOutCubic` uniform scaling and translation into the taskbar slot with a subtle tail fade. |
| `FadeSlide` | Restrained edgeward glide (~14% contraction) paired with smooth opacity fade-out. |
| `Suck` | Classic hidden macOS radial vortex pull drawing corners along curved arcs into the taskbar anchor. |
| `FlipCollapse` | Horizontal cosine perspective fold collapsing smoothly toward the taskbar slot. |

#### Maximize / Fullscreen / Restore Effects (`MacWindowMaximizeEffect`)

| Enum Value | Visual Behavior |
| :--- | :--- |
| `SmoothMorph` *(default, `280 ms`)* | Interpolates bounds and corner radius while cross-fading outgoing and incoming layout snapshots—eliminating layout-reflow tearing. |
| `SpringZoom` | Two-stage Apple elastic pullback (`0.935x`) followed by a damped harmonic launch into target bounds. |
| `LiquidExpand` | Organic morph paired with a liquid-droplet corner bloom, luminous specular rim, and diagonal glass light sheen. |
| `CrossFade` | Zero-stretch cinematic dissolve keeping each snapshot at its native aspect ratio. |
| `GlassBlur` | Space-style depth-of-field Gaussian blur pulse mid-flight that snaps sharp on landing. |
| `None` | Native instant maximize/restore without transition overlay. |

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;

// 1. Configure at startup via MacDesktopApp (or MacWindowOptions.TransitionOptions)
MacDesktopApp.Create()
    .UseTitle("MacUI.Sharp Studio")
    .UseMinimizeEffect(MacWindowMinimizeEffect.Genie, durationMs: 360)
    .UseMaximizeEffect(MacWindowMaximizeEffect.LiquidExpand, durationMs: 280)
    .ConfigureWindow((root, window) =>
    {
        // Trigger live desktop previews at any time
        // window.PlayMinimizeEffectPreview();
        // window.PlayMaximizeEffectPreview();
    })
    .UseContent(root => BuildWorkspace(root))
    .Run();

// 2. Hot-switch globally across all open windows at runtime (duration clamped to 80..2000 ms)
MacConfig.SetMinimizeEffect(MacWindowMinimizeEffect.Scale, durationMs: 320);
MacConfig.SetMaximizeEffect(MacWindowMaximizeEffect.SmoothMorph, durationMs: 280);
```

::: info Windows & Linux Platform Behavior
- **Windows (Win32)**: `Win32GenieAnimator` renders premultiplied BGRA32 frames onto a top-level `WS_EX_LAYERED` window via `UpdateLayeredWindow`, auto-detecting bottom/top/left/right taskbar edges with `SHAppBarMessage` and suppressing DWM transition flicker during dual-snapshot maximize morphs.
- **Linux (X11 / Wayland)**: `X11GenieAnimator` uses a 32-bit ARGB TrueColor `override_redirect` overlay on composited X11 desktops; on uncomposited X11 displays or Wayland sessions (where global window positioning is compositor-managed), it gracefully falls back to native minimize/maximize without throwing.
:::

---

## 5. Performance Modes, Frame Rate Unlocking & Bilingual `MacLocalization`

### 5.1 Three Performance Profiles (`MacPerformanceMode`)

`MacPerformanceMode` (`MacUI.Sharp.Abstractions`) tunes Liquid Glass blur cost, shadow caching, low-frequency indicator pacing, and Skia `GRContext` GPU cache budgets globally across all open windows.

| Profile (`MacPerformanceMode`) | Ideal Workload | Liquid Glass Blur | Shadows | Low-Freq Indicators | GPU Cache Budget | Idle Purge Delay | Auto Refresh Cap |
| :--- | :--- | :--- | :--- | :---: | :---: | :---: | :--- |
| **`PowerSaver`** | Battery-powered laptops, integrated GPUs, remote desktops | Lightweight frosted tint (skips Gaussian blur & SkSL refraction) | Fast dual-layer no-blur shadows | `20 FPS` | `24 MB` | `2 s` | `60 Hz` (unless overridden) |
| **`Balanced`** *(default)* | General Windows & Linux desktop apps | `0.5x` half-res cached blur (~4× fewer fragment ops) + SkSL edge rim | `SkiaShadowBitmapCache` (exact & 9-slice LRU textures) | `30 FPS` | `48 MB` | `5 s` | Native monitor Hz |
| **`HighQuality`** | Discrete-GPU workstations, high-performance visual showcases | `1.0x` full-res Gaussian blur + HiDPI grain + SkSL rim | Live full-quality Gaussian drop shadows | `60 FPS` | `96 MB` | `10 s` | Native monitor Hz |

::: tip 0 FPS Idle Sleep in Every Mode
Interactive transitions, springs, and scrolling always run at your active frame-rate policy. Once animations settle and no visual dirty rects remain, `MacElement.GetNextAnimationWakeDelaySeconds()` returns `null` and the Win32 / X11 / Wayland event loop blocks at **0 FPS (~0% CPU/GPU)**—even when frame rate is unlocked. During partial updates (such as a blinking caret), retained GPU offscreen layers (`IRetainedSurfaceCapability`) repaint only the dirty rectangle.
:::

### 5.2 Frame Rate Policies & Unlocking (`MacFrameRateLimitMode`)

Frame pacing is decoupled from visual quality via **`MacFrameRateLimitMode`** (`MacUI.Sharp.Abstractions`) and **`MacConfig.SetFrameRateLimit`**:

| Mode (`MacFrameRateLimitMode`) | Pacing Behavior | Swap-Chain VSync Behavior |
| :--- | :--- | :--- |
| **`AutoVSync`** *(default)* | Automatically tracks the host monitor's native refresh rate (60 / 120 / 144 / 240 / 360 Hz+; capped at 60 Hz under `PowerSaver`). | Enabled (tear-free sync with monitor). |
| **`FixedCap`** | Caps active animation frames to an explicit `TargetFps` in **`[15 .. 10000]`** (e.g. `60`, `120`, `144`, `240`, `360`). | Enabled only if `TargetFps` matches monitor Hz; otherwise disabled automatically so the driver does not throttle you. |
| **`Unlimited`** | Completely unlocks active animation throughput with zero artificial pacing delay while motion is active. | Dynamically disabled (`eglSwapInterval(0)` / `wglSwapIntervalEXT(0)` / `glXSwapIntervalEXT(0)`). |

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;

// 1. Configure performance & frame rate at startup
MacDesktopApp.Create()
    .UseTitle("High-Refresh Studio")
    .UsePerformanceMode(MacPerformanceMode.Balanced) // PowerSaver | Balanced | HighQuality
    .UseFrameRateMode(MacFrameRateLimitMode.FixedCap, targetFps: 144)
    // Or: .UseTargetFps(240) / .UseUnlimitedFrameRate(true)
    .UseContent(root => BuildWorkspace(root))
    .Run();

// 2. Adjust dynamically at runtime across all attached windows
MacConfig.SetPerformanceMode(MacPerformanceMode.HighQuality);

MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.AutoVSync, targetFps: 0);
MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.FixedCap, targetFps: 240);
MacConfig.SetFrameRateLimit(MacFrameRateLimitMode.Unlimited, targetFps: 0);

// Convenience properties equivalent to SetFrameRateLimit:
MacConfig.TargetFps = 144;        // Switches to FixedCap (<= 0 restores AutoVSync)
MacConfig.UnlockFrameRate = true; // Toggles Unlimited mode

// 3. Inspect real-time zero-allocation frame telemetry on any MacWindowRoot
MacFrameTelemetry stats = windowRoot.Telemetry;
Console.WriteLine(
    $"FPS={stats.Fps:0.0} | CPU={stats.LastFrameCpuMs:0.00}ms | " +
    $"Partial={stats.LastFrameWasPartialRepaint} ({stats.LastDirtyAreaPercent:0.0}%) | " +
    $"Culled={stats.CulledElementCount} | VRAM={stats.GpuResourceCacheMegabytes:0.0}MB ({stats.ActiveBackend})");
```

---

### 5.3 Bilingual & Multi-Language `MacLocalization` (JSON Dictionaries & CLDR Plurals)

**`MacLocalization`** (`MacUI.Sharp.Localization`) is a zero-dependency, thread-safe localization service shipping with built-in **English (`en-US`, default)** and **Simplified Chinese (`zh-CN`)** dictionaries. Switching languages at runtime updates every built-in control—calendars, date/range pickers, file dialogs, data grids, trees, charts, alerts, tour overlays, search fields, code editor, and property grid—without restarting the window.

#### Built-in Features

- **Hierarchical BCP-47 fallback**: Resolves `CurrentLanguage → parent/primary tags` (for example `zh-Hant-TW → zh-Hant → zh → zh-CN`, or `en-GB → en → en-US`) `→ en-US → zh-CN → explicit fallback → key`. Common aliases such as `"zh"`, `"zh_CN"`, and `"en"` normalize automatically.
- **Reflection-free JSON dictionaries**: `LoadJsonDictionary(lang, json)` and `LoadJsonFile(lang, path)` use `System.Text.Json.JsonDocument` on `.NET 8–11` and a built-in strict JSON parser on `.NET Framework 4.8`—100% NativeAOT-safe with zero external dependencies. Both flat objects and nested objects (flattened automatically via dot notation) are supported.
- **CLDR Pluralization (`GetPlural`)**:
  - Checks `"{baseKey}.zero"` first whenever `count == 0` (if registered).
  - **East Asian single-form** (`zh`, `ja`, `ko`): uses `"{baseKey}.other"` (falling back to `baseKey`).
  - **Western two-form** (`en`, `de`, `es`, `fr`, `it`, `pt`, `nl`, default): `|count| == 1` uses `".one"`, otherwise `".other"`.
  - **Slavic three-form** (`ru`, `uk`, `pl`): `mod10 == 1 && mod100 != 11` uses `".one"`, `mod10 ∈ 2..4 && mod100 ∉ 12..14` uses `".few"`, otherwise `".other"`.
  - Formats with the active language's `CultureInfo`, automatically substituting `count` as `{0}` when `formatArgs` is omitted.

```csharp
using MacUI.Sharp.Facades;
using MacUI.Sharp.Localization;

MacLocalization loc = MacLocalization.Current;

// 1. Load nested or flat JSON dictionaries (reflection-free, NativeAOT-safe)
const string enJson = """
{
  "notes": {
    "title": "MacNotes Studio",
    "savedCount": {
      "zero": "No notes saved",
      "one": "{0} note saved",
      "other": "{0} notes saved"
    }
  }
}
""";

const string zhJson = """
{
  "notes": {
    "title": "MacNotes 笔记工作室",
    "savedCount": {
      "zero": "暂无已保存笔记",
      "other": "已保存 {0} 篇笔记"
    }
  }
}
""";

loc.LoadJsonDictionary("en-US", enJson);
loc.LoadJsonDictionary("zh-CN", zhJson);
// Or load directly from UTF-8 files on disk:
// loc.LoadJsonFile("en-US", "Locales/en-US.json");

// 2. Resolve keys, CLDR plurals, formatted templates, and inline bilingual helpers
loc.CurrentLanguage = MacLocalization.English;
Console.WriteLine(loc.Get("notes.title"));                // "MacNotes Studio"
Console.WriteLine(loc.GetPlural("notes.savedCount", 0));  // "No notes saved"
Console.WriteLine(loc.GetPlural("notes.savedCount", 1));  // "1 note saved"
Console.WriteLine(loc.GetPlural("notes.savedCount", 12)); // "12 notes saved"

// 3. Hot-switch between English & Simplified Chinese (auto-invalidates all MacConfig-attached windows)
MacConfig.LanguageChanged += nextLang =>
{
    Console.WriteLine($"Active language switched to: {nextLang}");
};

MacConfig.ToggleLanguage();                               // Switches to "zh-CN"
Console.WriteLine(loc.GetPlural("notes.savedCount", 12)); // "已保存 12 篇笔记"
Console.WriteLine(loc.FormatMonthYear(2026, 6));          // "2026年6月"
Console.WriteLine(loc.Pick("立即应用", "Apply Now"));     // "立即应用"
```

---

## Further Reading

- [Quickstart Guide](/en/usage/getting-started) — Create your first Windows & Linux app with `MacUI.Sharp.Desktop` and official `dotnet new` templates.
- [130+ Controls Guide](/en/usage/controls-guide) — Browse layout containers, inputs, pickers, data grids, charts, and pro studio controls.
- [Headless Testing & F12 DevTools](/en/usage/headless-and-devtools) — Deterministically step `MacStoryboard` timelines in CI and inspect live telemetry with `F12`.
- [Platforms & Accessibility](/en/development/platforms-and-accessibility) — Deep dive into Win32, X11, Native Wayland, HiDPI, and UIA / AT-SPI2.
- [NativeAOT & Packaging](/en/development/nativeaot-and-packaging) — Trimming, `PublishAot=true`, and 5-TFM deployment (`net48` through `net11.0`).
- [FAQ & Troubleshooting](/en/help/faq-and-troubleshooting) — GPU fallback, Genie transitions, HiDPI text sharpness, and `.NET 4.8` tips.
