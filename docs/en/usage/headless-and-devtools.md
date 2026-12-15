# Headless UI Testing & Built-In `F12` DevTools

Two recurring tasks consume the most engineering time when building and maintaining desktop applications: **reliably regression-testing UI interactions and visual output in CI**, and **quickly diagnosing live layout, repaint, input-routing, and accessibility issues while running the app locally**.

**MacUI.Sharp `V1.0-BETA` (`1.0.0-beta.1`)** provides a complete, zero-reflection workflow for both:

1. **`MacUI.Sharp.Headless` NuGet SDK**: A dedicated, windowless UI testing package requiring zero GPU, zero X11/Wayland compositor, and zero Win32 window handles. It includes `MacTestSession`, the `MacVisualTreeQuery` query DSL, `MacSnapshotAssert` (offscreen Skia rendering API golden PNG diffs and perceptual dHash), and `MacAppBuilder.UseHeadless()` full-app bootstrapping across all 5 target frameworks.
2. **Built-In `F12` DevTools (`MacDevToolsOverlay`)**: Integrated directly into the core `MacUI.Sharp` library (`MacUI.Sharp.Diagnostics`) with no extra NuGet dependency. Implemented with **zero runtime reflection**, it works identically on **`.NET Framework 4.8`** and **`.NET 8 / 9 / 10 / 11`** (including `PublishAot=true` and IL trimming), providing 5 interactive inspector tabs and 4 live visual diagnostic overlays at the press of `F12`.

```mermaid
flowchart LR
    subgraph Headless["CI & Automated Testing (MacUI.Sharp.Headless)"]
        Builder["MacApp.Create().UseHeadless()"] --> Host["MacHeadlessPlatformHost<br/>MacHeadlessWindow (Virtual Screens / Clipboard)"]
        Session["MacTestSession<br/>Pointer / Keyboard / IME / Virtual Clock"] --> Root["MacWindowRoot<br/>Public Headless Input Dispatch · Visual Tree"]
        Root --> Query["MacVisualTreeQuery<br/>Name / AutomationId / Class / A11yRole"]
        Root --> Snap["MacSnapshotAssert<br/>Offscreen Skia · Golden PNG · dHash"]
    end

    subgraph DevTools["Live Inspection & Debugging (MacDevToolsOverlay · F12)"]
        Enable["UseDevTools(MacKey.F12)<br/>root.EnableDevTools() / --devtools"] --> Overlay["MacDevToolsOverlay"]
        Overlay --> Tabs["5 Inspector Tabs<br/>VisualTree · Properties · Events · Accessibility · Performance"]
        Overlay --> Visuals["4 Live Overlays<br/>Picker · Layout Bounds · Dirty-Rect Heatmap · Performance HUD"]
    end
```

---

## Part 1: `MacUI.Sharp.Headless` Automated UI Testing SDK

### 1.1 Installation & Display-Server-Free CI Benefits

Install **`MacUI.Sharp.Headless` (`1.0.0-beta.1`)** in your xUnit, NUnit, or MSTest project:

```bash
dotnet add package MacUI.Sharp.Headless --version 1.0.0-beta.1
```

The package transitively references `MacUI.Sharp` and `MacUI.Sharp.Skia`, and is engineered specifically for fast, deterministic desktop CI on **Windows** and **Linux**:

- **Zero GPU, zero X11/Wayland, zero Win32 windows**: Run `dotnet test` directly inside minimal Linux containers or headless Windows CI runners — **no `Xvfb`**, no Wayland compositor, no physical display, no GPU drivers, and no stray OS windows stealing focus during local test runs.
- **Full 5-TFM & NativeAOT support**: Multi-targets **`net48;net8.0;net9.0;net10.0;net11.0`** with `IsTrimmable=true` and `IsAotCompatible=true` on `.NET 8–11`. Every visual tree query, property inspector, and snapshot assertion runs with zero runtime reflection.
- **Deterministic virtual clock & rendering**: Eliminate flaky `Thread.Sleep` waits and real-time clock drift. Advance spring physics, transitions, and timed animations in fixed increments so every test run produces reproducible state and pixels.

---

### 1.2 Fluent Test Driver: `MacTestSession`

`MacTestSession` (namespace `MacUI.Sharp.Headless`) is the primary entry point for component and page-level end-to-end tests. Internally it hosts a `MacWindowRoot` paired with an isolated `InMemoryClipboard`, automatically performs an initial `Layout()` pass on creation, and exposes a fluent chaining API.

#### Creating a Session: `Create` and `FromWindow`

- **`MacTestSession.Create(MacElement content, float width = 960f, float height = 640f, float dpiScale = 1f, MacTheme? theme = null)`**: Wraps any control or page container inside a new `MacWindowRoot` (defaulting to `MacTheme.Light` when `theme` is `null`) and disposes owned resources cleanly when disposed.
- **`MacTestSession.FromWindow(MacWindowRoot root, float width = 960f, float height = 640f, float dpiScale = 1f)`**: Drives a pre-assembled `MacWindowRoot` (for example, one constructed by a window factory or `MacApp.Create()...BuildRoot()`) and automatically restores its original clipboard upon `Dispose()`.

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Theme;

// Option A: Wrap any control or page container in a fresh headless session
var form = BuildLoginPage();
using var session = MacTestSession.Create(
    content: form,
    width: 800f,
    height: 600f,
    dpiScale: 2f,
    theme: MacTheme.Dark(MacVisualStyle.LiquidGlass));

// Option B: Drive an already assembled MacWindowRoot
MacWindowRoot windowRoot = BuildFullStudioWindow();
using var windowSession = MacTestSession.FromWindow(
    root: windowRoot,
    width: 1280f,
    height: 820f,
    dpiScale: 1f);
```

#### Core Capabilities Reference

| Category | Members & Signatures | Description |
| :--- | :--- | :--- |
| **Viewport & Lifecycle** | `Layout()`, `Resize(width, height)`, `SetDpiScale(dpiScale)`, `SetWindowActive(isActive)`, `GetElementCenter(element)` | Runs measure/arrange passes, resizes the logical DIP viewport, switches DPI scale (e.g., `2f` for Retina snapshots), toggles window activation, and computes an element's window-space center point. |
| **Pointer Simulation** | `MoveTo(point/element, modifiers)`, `Click(point/element, button, modifiers, clickCount)`, `DoubleClick(point/element)`, `RightClick(point/element)`, `Drag(from, to, steps = 8, button, modifiers)`, `ScrollWheel(point/element, deltaX, deltaY, modifiers)` | Routes directly through `MacWindowRoot`'s real hit-testing, pointer capture, popup light-dismiss, tooltips, and scrolling pipeline. Every action provides both `MacPoint` and `MacElement` overloads. |
| **Keyboard, Text & IME** | `KeyDown(key, modifiers, isRepeat)`, `KeyUp(key, modifiers)`, `PressKey(key, modifiers, isRepeat)`, `TypeText(text)`, `SendImeComposition(preedit, cursorIndex, isActive = true, isCommitted = false, clauses = null)` | Simulates hotkeys, key chords, text typing (`TypeText` maps `\r\n`, `\n`, and `\r` to `MacKey.Enter`, and `\t` to `MacKey.Tab`), and CJK IME pre-edit/commit sequences with optional `MacImeClauseSpan` segments. |
| **Isolated Clipboard** | `SetClipboardText(text)`, `GetClipboardText()`, `session.Clipboard` (`InMemoryClipboard`) | Deterministic in-memory clipboard (implementing `IRichClipboard`) scoped to the test session — never reads or pollutes the host OS clipboard. Pass `null` to `SetClipboardText` to clear it. |
| **Virtual Animation Clock** | `StepTime(totalSeconds, steps = 1)`, `PumpUntilIdle(maxSeconds = 2.0, stepSeconds = 1.0 / 60.0)`, `VirtualClockSeconds` | Advances springs, transitions, and control animations deterministically. `PumpUntilIdle` stops early as soon as all animations settle and returns the number of steps executed. |
| **Rendering & Inspection** | `RenderToRecordingCanvas()`, `RenderToPngBytes()`, `RenderedFrameCount`, `FocusedElement`, `LastPointerPosition` | Renders onto a `RecordingCanvas` (automatically asserting `SaveDepth == 0` to catch unbalanced `Save`/`Restore` calls) or rasterizes a lossless offscreen Skia PNG byte array. |

#### Practical Example: Pointer, Keyboard, IME, Clipboard & Virtual Clock Together

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using Xunit;

public sealed class LoginAndEditorHeadlessTests
{
    [Fact]
    public void UserCanComposeIme_CopyPaste_DragSlider_AndSubmitForm()
    {
        var nameInput = new MacTextField("Enter nickname")
        {
            Name = "NameInput",
            AutomationId = "login.name"
        };
        var volumeSlider = new MacSlider(0, 100, 20)
        {
            Name = "VolumeSlider",
            Width = 220f
        };
        var submitBtn = new MacPushButton("Submit", MacButtonVariant.Primary)
        {
            Name = "SubmitButton"
        };
        var resultLabel = new MacLabel("Pending")
        {
            Name = "ResultLabel"
        };

        submitBtn.Clicked += () =>
            resultLabel.Text = $"{nameInput.Text}:{volumeSlider.Value:0}";

        var panel = new MacStackPanel(MacOrientation.Vertical, 12f)
            .AddRange(nameInput, volumeSlider, submitBtn, resultLabel);

        using var session = MacTestSession.Create(panel, width: 640f, height: 480f);

        // 1. Focus the text field and drive an IME pre-edit -> commit -> typed text sequence
        session
            .Click(nameInput)
            .SendImeComposition("nihao", cursorIndex: 5, isActive: true, isCommitted: false)
            .SendImeComposition("你好", cursorIndex: 2, isActive: false, isCommitted: true)
            .TypeText(" World");

        Assert.Equal("你好 World", nameInput.Text);
        Assert.Same(nameInput, session.FocusedElement);

        // 2. Verify Ctrl+A / Ctrl+C against the isolated in-memory clipboard
        session
            .PressKey(MacKey.A, MacKeyModifiers.Control)
            .PressKey(MacKey.C, MacKeyModifiers.Control);
        Assert.Equal("你好 World", session.GetClipboardText());

        // 3. Drag the slider from left to right across 8 linear interpolation steps
        MacPoint sliderLeft = new(volumeSlider.Bounds.Left + 8f, volumeSlider.Bounds.CenterY);
        MacPoint sliderRight = new(volumeSlider.Bounds.Right - 8f, volumeSlider.Bounds.CenterY);
        session.Drag(sliderLeft, sliderRight, steps: 8);
        Assert.True(volumeSlider.Value > 90.0);

        // 4. Submit and advance the virtual clock until spring animations settle
        session.Click(submitBtn);
        int pumpedSteps = session.PumpUntilIdle(maxSeconds: 2.0, stepSeconds: 1.0 / 60.0);
        Assert.True(pumpedSteps >= 0);
        Assert.StartsWith("你好 World:", resultLabel.Text);

        // 5. Render a full frame and verify balanced canvas Save/Restore depth (SaveDepth == 0)
        var recorded = session.RenderToRecordingCanvas();
        Assert.True(recorded.HasCommand("DrawText"));
    }
}
```

::: tip Asserting Mid-Transition States
When you need to verify an animation at an exact point in time (for instance, at `0.25s`), call `session.StepTime(0.25, steps: 15)` to advance 15 fixed `1/60s` frames. This preserves intermediate physics/easing states without depending on wall-clock timing.
:::

---

### 1.3 Visual Tree Query DSL: `MacVisualTreeQuery`

`MacVisualTreeQuery` (namespace `MacUI.Sharp.Headless`) provides reflection-free, cycle-guarded, depth-first extension methods on both **`MacElement`** and **`MacTestSession`**. When querying a `MacWindowRoot` or `MacTestSession`, traversal automatically spans `TitleBar`, `Sidebar`, `Content`, `ActiveOverlay`, `FeedbackOverlay`, `PopupLayer`, and any open popup entry contents — so testing context menus, dropdowns, and sheets requires no internal plumbing.

| Extension Method | Return Type | Behavior |
| :--- | :--- | :--- |
| `FindByName(name)` / `FindByName<T>(name)` | `MacElement?` / `T?` | Returns the first element whose `MacElement.Name` matches `name` (exact ordinal comparison); the generic overload also filters by control type `T`. |
| `FindByAutomationId(automationId)` / `FindByAutomationId<T>(automationId)` | `MacElement?` / `T?` | Returns the first element matching `MacElement.AutomationId` (exact ordinal comparison) — recommended for stable UI automation anchors. |
| `FindAll<T>(Func<T, bool>? predicate = null)` | `IReadOnlyList<T>` | Collects all elements of type `T` matching an optional predicate in depth-first order. |
| `FindFirst<T>(Func<T, bool>? predicate = null)` | `T?` | Returns the first element of type `T` matching an optional predicate. |
| `FindByClass(className)` / `FindByClass<T>(className)` | `IReadOnlyList<MacElement>` / `IReadOnlyList<T>` | Matches elements carrying the specified style class via `HasClass` (trimmed, case-insensitive ordinal matching). |
| `FindByAccessibilityRole(MacAccessibilityRole role)` | `IReadOnlyList<MacElement>` | Finds all elements reporting a given semantic accessibility role (e.g., `Button`, `TextBox`, `DataGrid`, `TabItem`). |
| `FindAtPoint(MacPoint windowPoint)` | `MacElement?` | Runs real window DIP coordinate hit-testing on `MacWindowRoot` or `MacTestSession`, honoring popups, overlays, visibility, and transforms. |
| `DumpVisualTree(int maxDepth = 32)` | `string` | Produces a human-readable, indented multi-line visual tree dump — invaluable in test failure diagnostics. |

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Primitives;

using var session = MacTestSession.Create(BuildSettingsPage(), width: 960f, height: 640f);

// Query by AutomationId, Name, style class, generic predicate, or accessibility role
var saveButton = session.FindByAutomationId<MacPushButton>("settings.save");
var titleLabel = session.FindByName<MacLabel>("SectionTitle");
var primaryButtons = session.FindByClass<MacPushButton>("primary-action");
var enabledSwitches = session.FindAll<MacSwitch>(sw => sw.IsEnabled);
var allButtons = session.FindByAccessibilityRole(MacAccessibilityRole.Button);

// Perform real window DIP coordinate hit-testing
MacElement? hit = session.FindAtPoint(new MacPoint(120f, 84f));

// Print an indented snapshot when diagnosing layout or hierarchy failures
string dump = session.DumpVisualTree(maxDepth: 12);
/* Sample output:
MacWindowRoot Bounds=(0, 0, 960, 640) Visible=true Focused=false AccessibilityRole=Window
  MacTitleBar Bounds=(0, 0, 960, 44) Visible=true Focused=false AccessibilityRole=TitleBar
  MacStackPanel Bounds=(0, 44, 960, 596) Visible=true Focused=false AccessibilityRole=Pane
    MacLabel Name="SectionTitle" Bounds=(24, 68, 200, 26) Visible=true Focused=false AccessibilityRole=Text
    MacPushButton AutomationId="settings.save" Bounds=(24, 110, 120, 32) Visible=true Focused=false Classes=[primary-action] AccessibilityRole=Button
*/
```

---

### 1.4 Offscreen Skia Snapshots & Golden PNG Assertions: `MacSnapshotAssert`

Beyond behavioral and tree assertions, **`MacSnapshotAssert`** (namespace `MacUI.Sharp.Headless`) leverages `MacUI.Sharp.Skia`'s offscreen software surface for deterministic **visual regression testing**:

- **Lossless offscreen PNG rendering**:
  - `MacSnapshotAssert.RenderToPngBytes(MacWindowRoot root, MacSize logicalSize, float dpiScale = 1f)`
  - `MacSnapshotAssert.RenderToPngBytes(MacElement element, MacSize logicalSize, float dpiScale = 1f, MacColor? clearColor = null)`
  - Or directly from an active session via `session.RenderToPngBytes()`.
- **Pixel-level diffing & vivid magenta (`#FF00FF`) diff PNGs**:
  - `MacSnapshotAssert.ComparePngBytes(expectedPng, actualPng, channelTolerance = 2, generateDiffImage = false)` decodes both PNG payloads into normalized `BGRA8888` buffers and returns an immutable **`MacImageDiffResult`** containing `DimensionsMatch`, `TotalPixels`, `DifferentPixels`, `DifferentPixelRatio`, `MaxChannelDelta`, `MeanAbsoluteError`, and optional `DiffPngBytes`.
  - Use `diff.IsMatch(maxDifferentPixelRatio: 0.002, maxChannelDelta: 255)` or `diff.ThrowIfMismatch(maxDifferentPixelRatio: 0.002, context: "...")` for clean assertions.
  - When `generateDiffImage: true` is passed, `diff.DiffPngBytes` encodes a visual diff PNG where matching regions appear as dimmed grayscale (preserving layout context) and every pixel exceeding `channelTolerance` is highlighted in vivid **magenta (`#FF00FF`)** — including safe handling when image dimensions differ.
- **Golden file workflow**:
  - `MacSnapshotAssert.CompareGoldenFile(goldenPngPath, actualPng, maxDifferentPixelRatio = 0.002, channelTolerance = 2, updateGoldenIfMissing = false, generateDiffImage = false)`
  - Set `updateGoldenIfMissing: true` locally (for example, via `UPDATE_GOLDENS=1`) to create parent directories and record missing golden baselines automatically. Keep it `false` in CI so missing baselines fail immediately with `FileNotFoundException`.
- **64-bit perceptual difference hash (dHash)**:
  - `MacSnapshotAssert.ComputePerceptualHash64(pngBytes)` resamples the image to a `9×8` grayscale grid using Rec. 601 luminance weights and compares adjacent horizontal pairs into a 64-bit fingerprint.
  - `MacSnapshotAssert.HammingDistance(hashA, hashB)` returns the differing bit count (`0..64`), making it easy to tolerate subtle cross-OS font-hinting variations (Windows ClearType vs. Linux FreeType) or cross-DPI captures while still catching genuine layout or color regressions.

```csharp
using System;
using System.IO;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Theme;
using Xunit;

public sealed class VisualRegressionTests
{
    [Fact]
    public void CardSnapshot_MatchesGoldenBaseline_AndPerceptualHash()
    {
        var card = new MacCard("Release Ready", "MacUI.Sharp V1.0-BETA")
        {
            Content = new MacPushButton("Deploy Now", MacButtonVariant.Primary)
        };

        using var session = MacTestSession.Create(
            card,
            width: 480f,
            height: 260f,
            dpiScale: 2f,
            theme: MacTheme.Light(MacVisualStyle.LiquidGlass));
        session.PumpUntilIdle();

        byte[] actualPng = session.RenderToPngBytes();

        string goldenPath = Path.Combine("Snapshots", "release-card-light-2x.png");
        bool recordIfMissing = string.Equals(
            Environment.GetEnvironmentVariable("UPDATE_GOLDENS"),
            "1",
            StringComparison.Ordinal);

        MacImageDiffResult diff = MacSnapshotAssert.CompareGoldenFile(
            goldenPngPath: goldenPath,
            actualPng: actualPng,
            maxDifferentPixelRatio: 0.002, // Allow up to 0.2% differing pixels
            channelTolerance: 2,           // Allow ±2 per-channel anti-aliasing variance
            updateGoldenIfMissing: recordIfMissing,
            generateDiffImage: true);

        if (!diff.IsMatch(maxDifferentPixelRatio: 0.002))
        {
            // Persist the vivid magenta (#FF00FF) diff image for CI artifact inspection
            if (diff.DiffPngBytes is not null)
            {
                Directory.CreateDirectory("TestArtifacts");
                File.WriteAllBytes(Path.Combine("TestArtifacts", "release-card-diff.png"), diff.DiffPngBytes);
            }

            diff.ThrowIfMismatch(
                maxDifferentPixelRatio: 0.002,
                context: nameof(CardSnapshot_MatchesGoldenBaseline_AndPerceptualHash));
        }

        // Pair with 64-bit perceptual dHash for resilient cross-OS font-hinting checks
        byte[] goldenBytes = File.ReadAllBytes(goldenPath);
        ulong goldenHash = MacSnapshotAssert.ComputePerceptualHash64(goldenBytes);
        ulong actualHash = MacSnapshotAssert.ComputePerceptualHash64(actualPng);
        int hamming = MacSnapshotAssert.HammingDistance(goldenHash, actualHash);
        Assert.InRange(hamming, 0, 2);
    }
}
```

---

### 1.5 Full-App Bootstrapping with `UseHeadless()` on `MacAppBuilder`

When you want to exercise your application's full startup pipeline — including `MacConfig`, `MacFeedbackHost`, `MacWindowManager`, `MacDispatcher`, global hotkeys, closing confirmation hooks, and multi-window coordination — chain **`.UseHeadless(...)`** (from `MacHeadlessExtensions`) directly on `MacAppBuilder`:

- **Automatic Skia text & image registration**: `UseHeadless()` idempotently calls `MacHeadlessExtensions.EnsureSkiaRegistered()`, wiring `SkiaTextMeasurer`, `SkiaHarfBuzzTextShaper`, `SkiaAnimatedImageDecoder`, and `SkiaResourceCaches` DPI listeners without reflection so headless measurement and shaping match live Windows/Linux windows.
- **Non-blocking CI defaults (`AutoQuitOnRun = true`)**: By default, `MacHeadlessPlatformHost.Run()` shows the main window, drains pending UI actions, pumps `AutoRunFrameCount` frames (default `1`), and exits cleanly so CI tests never hang. Set `AutoQuitOnRun = false` to test background `MacDispatcher.Post` work and explicit `Quit()` or window-close sequences.
- **Complete desktop capability emulation**: `MacHeadlessWindow` implements `IPlatformWindow` along with all optional capability interfaces (performance modes, dirty-rect presentation, IME, advanced window states, taskbar attention, max-size constraints, and OS drag-and-drop), while exposing observable test properties such as `FrameCount`, `PresentCount`, `LastRenderedPngBytes`, `LastRecordingCanvas`, `LastCursor`, and `LastImeCaretRect`.

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

public sealed class AppBootstrapHeadlessTests
{
    [Fact]
    public void AppBuilder_UseHeadless_RunsFullStartupPipelineWithoutOsWindow()
    {
        using var host = MacHeadlessExtensions.CreateHeadlessHost(
            dpiScale: 2f,
            defaultScreenSize: new MacSize(1920f, 1080f));

        // Capture offscreen Skia PNG bytes while Run() pumps initial frames
        host.RenderWithSkiaOnRun = true;
        host.AutoRunFrameCount = 2;

        // Optional: simulate a custom dual-monitor topology for MacScreen queries
        host.SetScreens(new[]
        {
            new MacScreenInfo("Headless-Primary", new MacRect(0, 0, 3840, 2160), new MacRect(0, 0, 3840, 2080), dpiScale: 2f, refreshRateHz: 120, isPrimary: true),
            new MacScreenInfo("Headless-Secondary", new MacRect(3840, 0, 1920, 1080), new MacRect(3840, 0, 1920, 1040), dpiScale: 1f, refreshRateHz: 60, isPrimary: false)
        });

        int screensSeen = 0;

        MacApp.Create()
            .UseHeadless(host)
            .UseTitle("CI Headless App")
            .UseSize(1024, 640)
            .UseTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseContent(_ => new MacCard("Startup Check", "Running windowless with zero GPU"))
            .ConfigureWindow((root, window) =>
            {
                // Runs once host.Run() registers the virtual screen provider
                host.PostToUiThread(() => screensSeen = MacScreen.AllScreens.Count);
                host.AdvanceTime(0.1);
            })
            .Run();

        byte[]? capturedFrame = host.MainWindow?.LastRenderedPngBytes;
        Assert.Equal(2, screensSeen);
        Assert.NotNull(capturedFrame);
        Assert.True(capturedFrame!.Length > 100);
    }
}
```

#### Running in GitHub Actions (No `Xvfb` Needed)

Standard `dotnet test` executes interaction and snapshot suites natively on both `windows-latest` and `ubuntu-latest` across all 5 target frameworks:

```yaml
- name: Run headless UI & snapshot regression tests
  run: dotnet test tests/MyApp.UiTests/MyApp.UiTests.csproj -c Release --no-restore
```

---

## Part 2: Built-In `F12` DevTools (`MacDevToolsOverlay`)

When building complex desktop interfaces, you often need immediate answers at runtime: *"What are this button's exact `Bounds` and `Margin`?"*, *"Which parent container marked this `KeyDown` event as `Handled`?"*, *"Why did scrolling this list invalidate the entire window?"*, or *"What does the accessibility tree expose to Windows Narrator or Linux Orca?"*

**`MacDevToolsOverlay`** lives directly inside the core `MacUI.Sharp` library (`MacUI.Sharp.Diagnostics`). It renders as a top-most overlay without mutating your application's visual tree, matches your active Light/Dark Classic Sequoia or Liquid Glass theme, and runs with **zero runtime reflection** — so it works seamlessly even in trimmed and `PublishAot=true` builds.

### 2.1 Three Ways to Enable DevTools

#### Option 1: Fluent Startup via `UseDevTools(MacKey.F12)` on `MacAppBuilder` / `MacDesktopApp`

Recommended for application entry points. Specify the toggle key (default `MacKey.F12`) and customize `MacDevToolsOptions`:

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Theme;

MacDesktopApp.Create()
    .UseTitle("My Studio App", "Press F12 to toggle built-in DevTools")
    .UseSize(1200, 760)
    .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
    .UseDevTools(MacKey.F12, options =>
    {
        options.ToggleModifiers = MacKeyModifiers.None; // Or MacKeyModifiers.Control | MacKeyModifiers.Shift
        options.DockPosition = MacDevToolsDockPosition.Right;
        options.PanelWidth = 380f;
        options.ShowPerformanceHud = true;
        options.ShowLayoutBounds = false;
        options.ShowDirtyRectHeatmap = false;
    })
    .UseContent(root => BuildWorkspace(root))
    .Run();
```

`MacDesktopApp.UseDevTools(MacKey.F12, configure)` is also available as a direct shorthand for `MacDesktopApp.Create().UseDevTools(...)`. To restrict DevTools to development builds only, wrap `.UseDevTools(MacKey.F12)` in `#if DEBUG`.

#### Option 2: Attach Dynamically to Any `MacWindowRoot` with `EnableDevTools`

Ideal for secondary windows, custom hosts, or headless diagnostic tests:

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Diagnostics;

MacDevToolsOverlay devTools = root.EnableDevTools(MacKey.F12, options =>
{
    options.DockPosition = MacDevToolsDockPosition.Bottom;
    options.PanelWidth = 320f;
    options.MaxEventLogEntries = 200;
    options.MaxFrameSamples = 120;
});

// Optionally open immediately on a specific tab instead of waiting for F12
devTools.Open(MacDevToolsTab.VisualTree);
```

#### Option 3: Launch the Official Demo or `MacNotes` with `--devtools`

Both official desktop sample apps — the 14-page showcase **`samples/MacUI.Sharp.Demo`** and the real-world 3-pane Markdown studio **`samples/MacNotes`** introduced in `V0.9-RC3` — wire up `F12` DevTools out of the box and support **`--devtools`** to open the inspector immediately on startup:

```bash
# Launch the 14-page Demo in English with F12 DevTools open immediately
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --devtools

# Combine Dark Liquid Glass theme with the floating Performance HUD
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --theme dark --style glass --devtools --show-hud

# Export an offscreen 2x Retina PNG of the Demo with DevTools rendered
dotnet run --project samples/MacUI.Sharp.Demo -f net10.0 -- --lang en --devtools --screenshot out/devtools-preview.png

# Launch the real-world MacNotes 3-pane Markdown studio with F12 DevTools open
dotnet run --project samples/MacNotes -f net10.0 -- --devtools
```

#### `MacDevToolsOptions` Reference

| Property | Type | Default | Description |
| :--- | :--- | :---: | :--- |
| `ToggleKey` | `MacKey` | `MacKey.F12` | Keyboard key that toggles the docked inspector panel. |
| `ToggleModifiers` | `MacKeyModifiers` | `MacKeyModifiers.None` | Required modifier keys paired with `ToggleKey` (e.g., `Control \| Shift`). |
| `DockPosition` | `MacDevToolsDockPosition` | `Right` | Inspector docking edge: `Right` or `Bottom`. |
| `PanelWidth` | `float` | `360f` | Preferred panel width in DIPs (or panel height when docked at `Bottom`). |
| `ShowPerformanceHud` | `bool` | `false` | Shows the floating frosted Liquid Glass Performance HUD pill. |
| `ShowLayoutBounds` | `bool` | `false` | Renders live layout bounds outlines and margin strips across the visual tree. |
| `ShowDirtyRectHeatmap` | `bool` | `false` | Renders the decaying dirty-rectangle repaint heatmap overlay. |
| `MaxEventLogEntries` | `int` | `200` | Bounded ring-buffer capacity for recorded input/routed events. |
| `MaxFrameSamples` | `int` | `120` | Bounded ring-buffer capacity for frame timing and memory telemetry samples. |

---

### 2.2 All Five Interactive Inspector Tabs (`MacDevToolsTab`)

When opened, the docked inspector displays 5 tabs (`Tree`, `Props`, `Events`, `A11y`, and `Perf`) covering hierarchy, control state, event routing, accessibility, and rendering performance:

| Tab (`MacDevToolsTab`) | Header Pill | Capabilities | Common Diagnostics |
| :--- | :---: | :--- | :--- |
| **1. `VisualTree`** | `Tree` | Live hierarchical view rooted at `MacWindowRoot` (including `TitleBar`, `Sidebar`, `Content`, `ActiveOverlay`, `FeedbackOverlay`, `PopupLayer`, and open popups). Displays expand/collapse chevrons, type names, identifiers, `[F]` focus badges, visibility shading, and arranged dimensions; selecting a row highlights the element live on the canvas. | Verify whether a popover, sheet, or overlay is mounted, inspect z-order/nesting, and locate hidden or zero-sized containers. |
| **2. `Properties`** | `Props` | Powered by `MacDevToolsInspector.ExtractProperties` using **static type pattern matching (zero reflection, 100% NativeAOT/trim-safe)**. Organizes properties into 5 sections: **Identity**, **Layout**, **State**, **Accessibility**, and **Control**. | Inspect `Bounds`, `WindowBounds`, `DesiredSize`, `Margin`, `Padding`, `ZIndex`, `IsVisible`, `Opacity`, plus control-specific state (masked password values & caret index on `MacTextField`, row/column/sort/filter info on `MacDataGrid`, rendered row counts on `MacVirtualListView`, zone metrics on `MacDockWorkspace`, and more). |
| **3. `Events`** | `Events` | Backed by the bounded ring buffer `MacDevToolsTelemetry.EventLog` (default `200` entries, newest-first display, one-click **Clear**, zero unbounded heap growth). Records UTC timestamp, event type badge (`PointerDown`, `KeyDown`, `TextInput`, `ImeComposition`, etc.), source element, payload details, and a green `H` badge when `Handled == true`. | Track down why a shortcut didn't fire, find which parent element swallowed a pointer/key event, or inspect live CJK IME pre-edit and commit event order. |
| **4. `Accessibility`** | `A11y` | Powered by `MacAccessibilityTreeBuilder` (`MacDevToolsInspector.BuildAccessibilityPreview`). Displays the complete UIA / AT-SPI2 node hierarchy **including virtual child nodes** (grid cells, tree nodes, virtual list rows, tab items, menu items, etc.) with `MacAccessibilityRole`, name, value, and `[focused]`, `[disabled]`, `[checked]`, `[expanded]`, `[selected]`, and `[live:...]` badges. | Audit screen-reader roles, accessible names, and virtualized child trees directly inside the app before testing with Windows Narrator or Linux Orca. |
| **5. `Performance`** | `Perf` | Backed by the bounded ring buffer `MacDevToolsTelemetry.FrameSamples` (default `120` frames) and `MacWindowRoot.Telemetry`. Displays 2×2 metric cards (`LIVE FPS`, `AVG FRAME`, `P95 LATENCY`, `MANAGED HEAP`), a live frame-time sparkline with a `16.7ms` (60 FPS) guide line, and runtime renderer stats (active backend, performance mode, frame-rate policy, total frames, and partial repaint ratio / dirty area %). | Catch scroll hitches and P95 frame-time spikes, verify partial-repaint efficiency, and compare performance profiles (`HighQuality`, `Balanced`, `PowerSaver`). |

---

### 2.3 All Four Live Visual Diagnostic Overlays

The DevTools header bar provides instant toggle pills (**`Pick`**, **`Box`**, **`Heat`**, **`HUD`**) for 4 canvas overlays. They can also be enabled upfront via `MacDevToolsOptions` or toggled programmatically on `MacDevToolsOverlay`, and **remain visible even when the docked inspector panel is closed**:

1. **Interactive Element Picker (`Pick` / `IsPickerMode`)**:
   - Move the cursor over any control in the window to highlight its translucent cyan content box, coral margin strips, emerald padding insets, and floating `Type#Name W×H` dimension badge.
   - Left-click locks the element into `SelectedElement`, automatically exits picker mode, and switches to the **Properties** tab with zero-reflection metadata populated. Press `Esc` or right-click to cancel picking.
2. **Layout Bounds Visualizer (`Box` / `ShowLayoutBounds`)**:
   - Outlines arranged element bounds (cyan) and margins (coral) across the live visual tree (up to 512 visible rects), immediately revealing clipped text, unexpected margins, overlapping elements, or unstretched containers.
3. **Dirty-Rect Repaint Heatmap (`Heat` / `ShowDirtyRectHeatmap`)**:
   - Captures every partial (`InvalidateVisual(dirtyBounds)`) and full-window invalidation, coalesces overlapping dirty rects in `MacDevToolsTelemetry` (up to `48` active regions) with hit-count badges (`×N`), shifts color from amber to crimson based on intensity and hit count, and smoothly decays over roughly `0.9` seconds.
   - **Rule of thumb**: An idle window should cool down to completely transparent; clicking a button or blinking a caret should flash only that small region. If a minor state update turns the whole window crimson, a control is triggering an unnecessary full-tree invalidation.
4. **Floating Performance HUD (`HUD` / `ShowPerformanceHud`)**:
   - Renders a compact, frosted Liquid Glass pill overlay showing live FPS, `Avg` and `P95` frame times, managed heap MB, and a 48-bar frame-time sparkline — ideal for low-distraction profiling during animations, dragging, or 100K-row virtualized scrolling.

---

### 2.4 Zero-Reflection Diagnostics APIs with NativeAOT & Headless Tests

Both **`MacDevToolsInspector`** and **`MacDevToolsTelemetry`** are public, zero-reflection, NativeAOT-safe APIs in `MacUI.Sharp.Diagnostics`. You can invoke them directly inside automated headless tests, custom diagnostics screens, or crash reports:

```csharp
using System;
using System.Collections.Generic;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Headless;

using var session = MacTestSession.Create(BuildDashboardPage(), width: 1024f, height: 700f);

// 1. Reflection-free visual tree flattening with case-insensitive search
//    (matches TypeName, Name, AutomationId, or AccessibilityName)
IReadOnlyList<MacDevToolsVisualNode> matchedNodes =
    MacDevToolsInspector.FlattenVisualTree(session.Root, searchFilter: "Button");

// 2. Reflection-free 5-category property extraction (Identity / Layout / State / Accessibility / Control)
if (matchedNodes.Count > 0)
{
    IReadOnlyList<MacDevToolsPropertyRow> rows =
        MacDevToolsInspector.ExtractProperties(matchedNodes[0].Element);
    foreach (MacDevToolsPropertyRow row in rows)
        Console.WriteLine($"[{row.Category}] {row.Name} = {row.Value}");
}

// 3. Flattened accessibility tree preview including virtual child nodes
IReadOnlyList<MacDevToolsA11yRow> a11yRows =
    MacDevToolsInspector.BuildAccessibilityPreview(session.Root);
Console.WriteLine($"Total accessible nodes (including virtual children): {a11yRows.Count}");

// 4. Enable and verify F12 DevTools overlays directly inside a headless test session
MacDevToolsOverlay devTools = session.Root.EnableDevTools(MacKey.F12, options =>
{
    options.ShowLayoutBounds = true;
    options.ShowDirtyRectHeatmap = true;
    options.ShowPerformanceHud = true;
});
devTools.Open();

// Verifies strictly balanced Save/Restore depth (SaveDepth == 0) with DevTools active
var canvas = session.RenderToRecordingCanvas();
byte[] devtoolsPng = session.RenderToPngBytes();
```

---

## Further Reading

- [Getting Started](/en/usage/getting-started) — Single-package setup, `dotnet new` templates, and running the Demo and `MacNotes`.
- [130+ Controls Guide](/en/usage/controls-guide) — Complete catalog of built-in controls, layouts, grids, charts, and editors.
- [Theming & Liquid Glass](/en/usage/theming-and-liquid-glass) — Light/Dark switching, Classic Sequoia vs. Liquid Glass, OKLCH palettes, and localization.
- [NativeAOT & Packaging](/en/development/nativeaot-and-packaging) — Trimming, `PublishAot=true`, 5-TFM multi-targeting, and NuGet package architecture.
- [Platforms & Accessibility](/en/development/platforms-and-accessibility) — Windows (Win32) & Linux (X11 / Native Wayland) backends, UIA, and AT-SPI2 details.
- [FAQ & Troubleshooting](/en/help/faq-and-troubleshooting) — Common build, Linux dependency, and rendering questions.
