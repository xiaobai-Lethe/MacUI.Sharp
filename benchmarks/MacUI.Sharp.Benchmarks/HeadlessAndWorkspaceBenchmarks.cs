using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using MacNotes;
using MacNotes.Models;
using MacNotes.Services;
using MacNotes.ViewModels;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Benchmarks;

/// <summary>
/// BenchmarkDotNet suite measuring V0.9-RC4 headless workspace and tooling hot paths:
/// full 3-pane <c>MacNotes</c> layout and <see cref="RecordingCanvas"/> rendering via <see cref="MacTestSession"/>,
/// live accessibility tree construction via <see cref="MacAccessibilityTreeBuilder"/>,
/// zero-reflection DevTools visual tree inspection via <see cref="MacDevToolsInspector"/>,
/// bilingual <see cref="MacMarkdownView"/> parse + layout + <see cref="SkiaMacCanvas"/> rendering,
/// and reflection-free <see cref="NoteStore"/> JSON serialization round-trips.
/// </summary>
[MemoryDiagnoser]
public class HeadlessAndWorkspaceBenchmarks
{
    private const float WorkspaceWidthPrimary = 1280f;
    private const float WorkspaceHeightPrimary = 800f;
    private const float WorkspaceWidthAlternate = 1248f;
    private const float WorkspaceHeightAlternate = 792f;

    private const int MarkdownViewportWidth = 760;
    private const int MarkdownViewportHeight = 520;
    private const int AdditionalBenchmarkNotes = 12;

    private string? _previousLanguage;
    private bool _savedLanguage;

    private MacNotesViewModel? _macNotesViewModel;
    private MacWindowRoot? _macNotesRoot;
    private MacTestSession? _macNotesSession;
    private MacAccessibilityTreeBuilder? _accessibilityBuilder;

    private SkiaSurfaceHost? _markdownSurfaceHost;
    private SkiaMacCanvas? _markdownCanvas;
    private MacMarkdownView? _markdownView;
    private string _bilingualMarkdownA = string.Empty;
    private string _bilingualMarkdownB = string.Empty;

    private NoteStore? _sourceNoteStore;
    private NoteStore? _roundTripNoteStore;

    private int _layoutToggle;
    private int _markdownVariantCursor;
    private bool _isInitialized;

    /// <summary>
    /// Initializes headless Skia services, the 3-pane <c>MacNotes</c> workspace hosted in a
    /// <see cref="MacTestSession"/>, accessibility and DevTools inspection targets, a software
    /// Skia surface for bilingual <see cref="MacMarkdownView"/> rendering, and a populated
    /// <see cref="NoteStore"/> dataset for zero-reflection JSON round-trips.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        Cleanup();

        MacHeadlessExtensions.EnsureSkiaRegistered();

        try
        {
            _previousLanguage = MacLocalization.Current.CurrentLanguage;
            _savedLanguage = true;
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;

            _macNotesViewModel = new MacNotesViewModel();
            _macNotesRoot = MacNotesWindowFactory.CreateWindow(
                viewModel: _macNotesViewModel,
                enableDevTools: true,
                openDevTools: false);
            _macNotesSession = MacTestSession.FromWindow(
                _macNotesRoot,
                width: WorkspaceWidthPrimary,
                height: WorkspaceHeightPrimary,
                dpiScale: 1f);

            // Warm initial layout, glyph caches, and recording pass outside timed iterations.
            _ = _macNotesSession.RenderToRecordingCanvas();

            _accessibilityBuilder = new MacAccessibilityTreeBuilder(_macNotesRoot);
            _ = _accessibilityBuilder.BuildAccessibilityTree();
            _ = MacDevToolsInspector.FlattenVisualTree(_macNotesRoot);

            MacTheme markdownTheme = MacTheme.Light(MacVisualStyle.LiquidGlass);
            _markdownSurfaceHost = SkiaSurfaceHost.CreateSoftware(MarkdownViewportWidth, MarkdownViewportHeight);
            _markdownSurfaceHost.ApplyPerformanceMode(MacPerformanceMode.Balanced);
            _markdownCanvas = _markdownSurfaceHost.CreateCanvas();

            _bilingualMarkdownA = BuildRichBilingualMarkdownDocument("Rev-A");
            _bilingualMarkdownB = BuildRichBilingualMarkdownDocument("Rev-B");

            _markdownView = new MacMarkdownView(_bilingualMarkdownB)
            {
                LocalTheme = markdownTheme,
                AllowSelection = true
            };
            _markdownView.Measure(new MacSize(MarkdownViewportWidth, MarkdownViewportHeight));
            _markdownView.Arrange(new MacRect(0f, 0f, MarkdownViewportWidth, MarkdownViewportHeight));
            _markdownCanvas.ResetFrameState();
            _markdownCanvas.Clear(MacColor.White);
            _markdownView.Render(_markdownCanvas);

            _sourceNoteStore = BuildBenchmarkNoteStore();
            _roundTripNoteStore = new NoteStore();

            // Prime JSON serializer/parser warm paths.
            string warmupJson = _sourceNoteStore.SaveToJson();
            if (!_roundTripNoteStore.LoadFromJson(warmupJson))
            {
                throw new InvalidOperationException("Failed to warm up NoteStore JSON round-trip.");
            }

            _layoutToggle = 0;
            _markdownVariantCursor = 0;
            _isInitialized = true;
        }
        catch
        {
            Cleanup();
            throw;
        }
    }

    /// <summary>
    /// Deterministically disposes headless sessions, ViewModels, native Skia surfaces, and restores
    /// global localization state.
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _isInitialized = false;

        _macNotesSession?.Dispose();
        _macNotesSession = null;

        if (_macNotesRoot is not null)
        {
            _macNotesRoot.PopupLayer.DismissAllLightDismiss();
            _macNotesRoot.FocusManager.ClearFocus();
            _macNotesRoot.TitleBar.TrailingContent = null;
            _macNotesRoot.Sidebar = null;
            _macNotesRoot.Content = null;
            _macNotesRoot = null;
        }

        _macNotesViewModel?.Dispose();
        _macNotesViewModel = null;
        _accessibilityBuilder = null;

        _markdownCanvas?.Dispose();
        _markdownCanvas = null;

        _markdownSurfaceHost?.Dispose();
        _markdownSurfaceHost = null;

        _markdownView = null;
        _bilingualMarkdownA = string.Empty;
        _bilingualMarkdownB = string.Empty;
        _sourceNoteStore = null;
        _roundTripNoteStore = null;

        if (_savedLanguage)
        {
            if (!string.IsNullOrEmpty(_previousLanguage))
            {
                MacLocalization.Current.CurrentLanguage = _previousLanguage!;
            }

            _previousLanguage = null;
            _savedLanguage = false;
        }
    }

    /// <summary>
    /// Runs a full 3-pane <c>MacNotes</c> layout pass (alternating realistic viewport sizes so
    /// <see cref="MacWindowRoot"/> re-measures and re-arranges all panes) followed by a balanced
    /// <see cref="RecordingCanvas"/> frame render through <see cref="MacTestSession"/>.
    /// </summary>
    [Benchmark]
    public int MacNotes_HeadlessLayoutAndRecordingRender()
    {
        MacTestSession session = _macNotesSession
            ?? throw new InvalidOperationException("HeadlessAndWorkspaceBenchmarks.Setup() must run before benchmarking.");

        bool useAlternate = (_layoutToggle++ & 1) != 0;
        float width = useAlternate ? WorkspaceWidthAlternate : WorkspaceWidthPrimary;
        float height = useAlternate ? WorkspaceHeightAlternate : WorkspaceHeightPrimary;

        session.Resize(width, height);
        RecordingCanvas canvas = session.RenderToRecordingCanvas();
        return canvas.Records.Count;
    }

    /// <summary>
    /// Builds a full immutable accessibility snapshot tree of the live 3-pane <c>MacNotes</c>
    /// workspace via <see cref="MacAccessibilityTreeBuilder.BuildAccessibilityTree"/>.
    /// </summary>
    [Benchmark]
    public int MacNotes_AccessibilityTree_Build()
    {
        MacAccessibilityTreeBuilder builder = _accessibilityBuilder
            ?? throw new InvalidOperationException("HeadlessAndWorkspaceBenchmarks.Setup() must run before benchmarking.");

        MacAccessibilityNode rootNode = builder.BuildAccessibilityTree();
        return CountAccessibilityNodes(rootNode);
    }

    /// <summary>
    /// Traverses and flattens the complete live 3-pane <c>MacNotes</c> visual tree via the
    /// reflection-free <see cref="MacDevToolsInspector.FlattenVisualTree"/> inspector.
    /// </summary>
    [Benchmark]
    public int MacNotes_DevToolsInspector_BuildTree()
    {
        MacWindowRoot root = _macNotesRoot
            ?? throw new InvalidOperationException("HeadlessAndWorkspaceBenchmarks.Setup() must run before benchmarking.");

        IReadOnlyList<MacDevToolsVisualNode> visualTree = MacDevToolsInspector.FlattenVisualTree(root);
        return visualTree.Count;
    }

    /// <summary>
    /// Parses a rich bilingual (English + Simplified Chinese) Markdown document with headings,
    /// CJK/Latin wrapped GFM task lists, tables, blockquotes, and syntax-highlighted fenced code blocks,
    /// rebuilds full <see cref="MacMarkdownView"/> layout, and renders onto <see cref="SkiaMacCanvas"/>.
    /// </summary>
    [Benchmark]
    public int MarkdownView_Bilingual_ParseLayoutAndRender()
    {
        MacMarkdownView view = _markdownView
            ?? throw new InvalidOperationException("HeadlessAndWorkspaceBenchmarks.Setup() must run before benchmarking.");
        SkiaMacCanvas canvas = _markdownCanvas
            ?? throw new InvalidOperationException("HeadlessAndWorkspaceBenchmarks.Setup() must run before benchmarking.");

        string markdown = (_markdownVariantCursor++ & 1) == 0
            ? _bilingualMarkdownA
            : _bilingualMarkdownB;

        view.Markdown = markdown;
        view.Measure(new MacSize(MarkdownViewportWidth, MarkdownViewportHeight));
        view.Arrange(new MacRect(0f, 0f, MarkdownViewportWidth, MarkdownViewportHeight));
        canvas.ResetFrameState();
        canvas.Clear(MacColor.White);
        view.Render(canvas);
        return view.Blocks.Count;
    }

    /// <summary>
    /// Executes a complete zero-reflection JSON serialization and deserialization round-trip on a
    /// multi-note bilingual <see cref="NoteStore"/> via <see cref="NoteStore.SaveToJson"/> and
    /// <see cref="NoteStore.LoadFromJson"/>.
    /// </summary>
    [Benchmark]
    public int NoteStore_ZeroReflectionJson_RoundTrip()
    {
        NoteStore source = _sourceNoteStore
            ?? throw new InvalidOperationException("HeadlessAndWorkspaceBenchmarks.Setup() must run before benchmarking.");
        NoteStore target = _roundTripNoteStore
            ?? throw new InvalidOperationException("HeadlessAndWorkspaceBenchmarks.Setup() must run before benchmarking.");

        string json = source.SaveToJson();
        if (!target.LoadFromJson(json))
        {
            throw new InvalidOperationException("NoteStore.LoadFromJson returned false during benchmark round-trip.");
        }

        return target.Notes.Count;
    }

    /// <summary>
    /// Executes every <see cref="BenchmarkAttribute"/> method once, validates core workspace,
    /// accessibility, DevTools, Markdown layout rebuild, and JSON round-trip invariants, and returns
    /// a concise verification summary for <c>--smoke</c>.
    /// </summary>
    public string RunSmokeVerification()
    {
        bool ownedSetup = false;
        if (!_isInitialized)
        {
            Setup();
            ownedSetup = true;
        }

        try
        {
            int drawRecords = MacNotes_HeadlessLayoutAndRecordingRender();
            if (drawRecords < 50)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Expected MacNotes RecordingCanvas to capture >= 50 draw commands, got {0}.",
                        drawRecords));
            }

            int a11yNodes = MacNotes_AccessibilityTree_Build();
            if (a11yNodes < 15)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Expected MacNotes accessibility tree to contain >= 15 nodes, got {0}.",
                        a11yNodes));
            }

            MacAccessibilityNode verifyRoot = _accessibilityBuilder!.BuildAccessibilityTree();
            if (verifyRoot.Role != MacAccessibilityRole.Window)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Expected accessibility root role Window, got {0}.",
                        verifyRoot.Role));
            }

            int devToolsNodes = MacNotes_DevToolsInspector_BuildTree();
            if (devToolsNodes < 15)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Expected MacDevToolsInspector visual tree to contain >= 15 nodes, got {0}.",
                        devToolsNodes));
            }

            MacMarkdownView markdownView = _markdownView
                ?? throw new InvalidOperationException("MarkdownView was not initialized.");
            long rebuildsBefore = markdownView.LayoutRebuildCount;
            int markdownBlocks = MarkdownView_Bilingual_ParseLayoutAndRender();
            long rebuildsDelta = markdownView.LayoutRebuildCount - rebuildsBefore;

            if (markdownBlocks < 16 || markdownView.CodeBlockCount < 2 || rebuildsDelta < 1)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Unexpected bilingual Markdown parse/layout metrics: blocks={0}, codeBlocks={1}, rebuildsDelta={2}.",
                        markdownBlocks,
                        markdownView.CodeBlockCount,
                        rebuildsDelta));
            }

            NoteStore sourceStore = _sourceNoteStore
                ?? throw new InvalidOperationException("Source NoteStore was not initialized.");
            NoteStore targetStore = _roundTripNoteStore
                ?? throw new InvalidOperationException("Round-trip NoteStore was not initialized.");

            int restoredNotes = NoteStore_ZeroReflectionJson_RoundTrip();
            if (restoredNotes != sourceStore.Notes.Count ||
                targetStore.Folders.Count != sourceStore.Folders.Count ||
                restoredNotes < 16)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "NoteStore JSON round-trip mismatch: expected {0} notes / {1} folders, got {2} notes / {3} folders.",
                        sourceStore.Notes.Count,
                        sourceStore.Folders.Count,
                        restoredNotes,
                        targetStore.Folders.Count));
            }

            if (!string.Equals(sourceStore.Notes[0].Title, targetStore.Notes[0].Title, StringComparison.Ordinal) ||
                !string.Equals(sourceStore.Notes[0].MarkdownBody, targetStore.Notes[0].MarkdownBody, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("NoteStore JSON round-trip altered primary note content.");
            }

            int jsonChars = sourceStore.SaveToJson().Length;

            return string.Format(
                CultureInfo.InvariantCulture,
                "macNotesRecords={0}, a11yNodes={1}, devToolsNodes={2}, markdownBlocks={3} (code={4}, rebuilds+{5}), jsonRoundTrip={6}notes/{7}ch",
                drawRecords,
                a11yNodes,
                devToolsNodes,
                markdownBlocks,
                markdownView.CodeBlockCount,
                rebuildsDelta,
                restoredNotes,
                jsonChars);
        }
        finally
        {
            if (ownedSetup)
            {
                Cleanup();
            }
        }
    }

    private static int CountAccessibilityNodes(MacAccessibilityNode node)
    {
        int count = 1;
        IReadOnlyList<MacAccessibilityNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            count += CountAccessibilityNodes(children[i]);
        }

        return count;
    }

    private static string BuildRichBilingualMarkdownDocument(string revisionTag)
    {
        var sb = new StringBuilder(6144);
        sb.Append("# MacUI.Sharp V0.9-RC4 无头测试与工作区架构指南 (").Append(revisionTag).Append(")\n\n");
        sb.Append("面向 **Windows (Win32)** 与 **Linux (X11 / Native Wayland)** 的跨平台仿 macOS 桌面 UI 框架，")
          .Append("基于 *SkiaSharp* 高分屏渲染API、`MacUI.Sharp.Headless` 无头会话与零反射 ~~Legacy Reflection~~ NativeAOT 架构构建。")
          .Append("访问 [MacUI.Sharp 文档站](https://xiaobai-lethe.github.io/MacUI.Sharp/) 查看完整规范。\n\n");

        sb.Append("## 1. 发布验收清单 / Pre-Flight Acceptance Checklist\n\n");
        sb.Append("- [x] 完成 `MacMarkdownView` 在中英文（CJK / Latin）混排与任务列表缩进悬挂折行下的精确换行排版测量与视觉对齐\n");
        sb.Append("- [x] 收紧围栏代码块在 Skia 渲染API 中的圆角容器裁剪边界，确保超长代码行不会溢出容器圆角边缘\n");
        sb.Append("- [x] 全链路加固 `MacWindowRoot`、`MacPopupLayer`、`MacDevToolsOverlay` 与 `MacTestSession` 的销毁与零泄漏清理\n");
        sb.Append("- [ ] 执行 5-TFM (`net48;net8.0;net9.0;net10.0;net11.0`) 浸泡测试与 `samples/MacNotes` NativeAOT 发布验证\n\n");

        sb.Append("## 2. 核心子系统指标矩阵 / Subsystem Matrix\n\n");
        sb.Append("| 子系统 / Subsystem | 渲染API / Host | 目标框架 / TFMs | 状态 / Status |\n");
        sb.Append("| --- | --- | --- | --- |\n");
        sb.Append("| MacUI.Sharp.Headless | Skia Offscreen & RecordingCanvas | net48; net8.0–net11.0 | Ready |\n");
        sb.Append("| MacAccessibilityTreeBuilder | Win32 UIA & Linux AT-SPI2 | net48; net8.0–net11.0 | Ready |\n");
        sb.Append("| MacDevToolsInspector | Zero-Reflection Visual Tree | net48; net8.0–net11.0 | Ready |\n");
        sb.Append("| MacNotes Reference App | Win32 / X11 / Wayland + Skia | net48; net8.0–net11.0 | Ready |\n\n");

        sb.Append("> **架构提示 / Architecture Note**：所有基准测试与持久化服务均遵循零反射原则，")
          .Append("确保在 `PublishAot=true` 与 `IsTrimmable=true` 条件下实现零告警编译与确定性内存行为。\n\n");

        sb.Append("## 3. 无头会话与开发者工具示例 / Headless Session & DevTools Sample\n\n");
        sb.Append("通过 `MacTestSession` 可在无显示服务器的 CI 环境中驱动完整三栏布局、键盘输入、")
          .Append("录制画布断言以及 **Skia 离屏快照**，并与内置 `F12` 开发者工具共享同一套零反射检查器。\n\n");
        sb.Append("```csharp\n");
        sb.Append("using MacNotes;\n");
        sb.Append("using MacNotes.ViewModels;\n");
        sb.Append("using MacUI.Sharp.Diagnostics;\n");
        sb.Append("using MacUI.Sharp.Headless;\n\n");
        sb.Append("MacHeadlessExtensions.EnsureSkiaRegistered();\n");
        sb.Append("using var vm = new MacNotesViewModel();\n");
        sb.Append("var root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: true);\n");
        sb.Append("using var session = MacTestSession.FromWindow(root, width: 1280f, height: 800f, dpiScale: 1f);\n");
        sb.Append("var recordingCanvas = session.RenderToRecordingCanvas(); // Balanced SaveDepth == 0 across all 3 panes\n");
        sb.Append("var visualTree = MacDevToolsInspector.FlattenVisualTree(root);\n");
        sb.Append("```\n\n");

        sb.Append("---\n\n");

        sb.Append("## 4. 零反射 JSON 快照格式 / Reflection-Free JSON Snapshot\n\n");
        sb.Append("```json\n");
        sb.Append("{\n");
        sb.Append("  \"version\": 1,\n");
        sb.Append("  \"savedUtc\": \"2026-12-15T02:00:00Z\",\n");
        sb.Append("  \"folders\": [\"all\", \"pinned\", \"engineering\", \"ideas\", \"trash\"],\n");
        sb.Append("  \"renderingApi\": \"SkiaSharp HiDPI Retained Offscreen Layer\"\n");
        sb.Append("}\n");
        sb.Append("```\n\n");

        sb.Append("### 5. 关键验证步骤 / Verification Steps\n\n");
        sb.Append("1. 使用 `MacTestSession.FromWindow` 驱动三栏布局并验证 `RecordingCanvas.SaveDepth == 0`。\n");
        sb.Append("2. 构建实时可访问性树，校验 Windows UIA 与 Linux AT-SPI2 节点语义完整无 `Custom` 回退。\n");
        sb.Append("3. 触发 `MacDevToolsInspector.FlattenVisualTree` 与属性提取，确认零反射安全运行。\n");
        sb.Append("4. 往返序列化 `NoteStore.SaveToJson()` 与 `NoteStore.LoadFromJson()`，核对 CJK 字符与转义字符零丢失。\n\n");

        sb.Append("### 6. 平台与渲染API 特性 / Platform & Rendering API Highlights\n\n");
        sb.Append("- **Windows (Win32)**：WGL / ANGLE EGL / Software 渲染API 自动探测与 ClearType 高分屏文本。\n");
        sb.Append("- **Linux (X11 & Native Wayland)**：支持 X11 GLX/Vulkan/Software 与原生 Wayland EGL/SHM 无缝切换。\n");
        sb.Append("- **双视觉风格**：Classic Sequoia 与 macOS 26 Liquid Glass 共享统一语义主题令牌与 OKLCH 强调色。\n\n");

        sb.Append("本基准文档同时覆盖标题、混排段落、任务列表、表格、引用块、双语言围栏代码块、分割线、有序列表与无序列表，")
          .Append("用于精准量化 `MacMarkdownView` 的端到端解析、布局与 Skia 渲染API 绘制开销。\n");

        return sb.ToString();
    }

    private static NoteStore BuildBenchmarkNoteStore()
    {
        NoteStore store = NoteStore.CreateSampleStore();
        DateTime baseTime = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

        for (int i = 1; i <= AdditionalBenchmarkNotes; i++)
        {
            string folderId = (i & 1) == 0 ? NoteStore.EngineeringFolderId : NoteStore.IdeasFolderId;
            string idx = i.ToString("D2", CultureInfo.InvariantCulture);

            NoteDocument note = store.CreateNote(
                folderId: folderId,
                title: $"V0.9-RC4 基准笔记 #{idx} — \"Liquid Glass\" & Skia 渲染API",
                markdownBody:
                    $"# Benchmark Note #{idx} / 渲染API 与无头测试记录\n\n" +
                    $"Validated deterministic layout, CJK wrapping, and escaped path `C:\\workspace\\notes\\note-{idx}.json`.\n\n" +
                    "## Checklist\n" +
                    "- [x] Balanced `RecordingCanvas` frame output\n" +
                    "- [x] Zero-reflection JSON persistence with \"quotes\" and \\backslashes\\\n" +
                    "- [ ] Track P95 frame latency across 60Hz–240Hz profiles\n\n" +
                    "```csharp\n" +
                    $"var payload_{idx} = store.SaveToJson();\n" +
                    $"bool ok_{idx} = target.LoadFromJson(payload_{idx});\n" +
                    "```\n");

            note.Tags.Add("benchmark");
            note.Tags.Add("v09-rc4");
            note.Tags.Add((i & 1) == 0 ? "engineering" : "design-中文");
            note.IsPinned = i <= 2;

            if (i > AdditionalBenchmarkNotes - 2)
            {
                store.DeleteNote(note.Id, permanent: false);
            }

            note.CreatedUtc = baseTime.AddHours(i * 6);
            note.UpdatedUtc = baseTime.AddHours(i * 6 + 3);
        }

        return store;
    }
}
