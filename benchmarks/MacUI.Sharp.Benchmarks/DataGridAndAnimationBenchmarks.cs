using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;

namespace MacUI.Sharp.Benchmarks;

/// <summary>
/// BenchmarkDotNet suite measuring virtualized 100,000-row <see cref="MacDataGrid"/> viewport rendering,
/// cached-layout scroll rendering for 200-line <see cref="MacTextArea"/> and 200-block <see cref="MacMarkdownView"/>,
/// reusable <see cref="MacGenieRenderSession"/> warp frames, and 128-instance <see cref="SpringAnimation"/> RK4 stepping.
/// </summary>
[MemoryDiagnoser]
public class DataGridAndAnimationBenchmarks
{
    private const int ViewportWidth = 960;
    private const int ViewportHeight = 540;
    private const float TextAreaWidth = 560f;
    private const float TextAreaHeight = 420f;
    private const float MarkdownWidth = 680f;
    private const float MarkdownHeight = 480f;

    private const int DataGridRowCount = 100_000;
    private const int TextAreaLineCount = 200;
    private const int MarkdownSectionCount = 50;
    private const int SpringCount = 128;
    private const double SpringStepSeconds = 1.0 / 120.0;

    private const int GenieWindowWidth = 640;
    private const int GenieWindowHeight = 400;
    private const float GenieProgress = 0.45f;
    private const int GenieMeshCols = 24;
    private const int GenieMeshRows = 32;

    private SkiaSurfaceHost? _surfaceHost;
    private SkiaMacCanvas? _canvas;
    private MacDataGrid? _dataGrid;
    private MacTextArea? _textArea;
    private MacMarkdownView? _markdownView;
    private SKSurface? _genieSurface;
    private SKImage? _genieSourceImage;
    private MacGenieRenderSession? _genieSession;
    private MacGenieGeometry _genieGeometry;
    private SpringAnimation[] _springs = Array.Empty<SpringAnimation>();

    private float _dataGridMaxScroll;
    private float _textAreaMaxScroll;
    private float _markdownMaxScroll;
    private long _textAreaBaselineLayoutRebuilds;
    private long _markdownBaselineLayoutRebuilds;
    private int _dataGridScrollStep;
    private int _textAreaScrollStep;
    private int _markdownScrollStep;
    private bool _isInitialized;

    /// <summary>
    /// Initializes reusable Skia surfaces, controls (100k-row DataGrid, 200-line TextArea, 200-block MarkdownView),
    /// a <see cref="MacGenieRenderSession"/> with a pre-rendered source <see cref="SKImage"/>, and 128 spring animators.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        Cleanup();

        SkiaTextMeasurer.EnsureRegistered();
        SkiaHarfBuzzTextShaper.EnsureRegistered();

        try
        {
            MacTheme theme = MacTheme.Light(MacVisualStyle.LiquidGlass);

            _surfaceHost = SkiaSurfaceHost.CreateSoftware(ViewportWidth, ViewportHeight);
            _canvas = _surfaceHost.CreateCanvas();

            _dataGrid = BuildDataGrid(theme);
            _dataGrid.Measure(new MacSize(ViewportWidth, ViewportHeight));
            _dataGrid.Arrange(new MacRect(0f, 0f, ViewportWidth, ViewportHeight));
            _canvas.ResetFrameState();
            _canvas.Clear(MacColor.White);
            _dataGrid.Render(_canvas);
            _dataGridMaxScroll = _dataGrid.MaxScrollOffsetY;

            _textArea = BuildTextArea(theme);
            _textArea.Measure(new MacSize(TextAreaWidth, TextAreaHeight));
            _textArea.Arrange(new MacRect(0f, 0f, TextAreaWidth, TextAreaHeight));
            _canvas.ResetFrameState();
            _canvas.Clear(MacColor.White);
            _textArea.Render(_canvas);
            _textArea.ScrollOffsetY = float.MaxValue;
            _textAreaMaxScroll = _textArea.ScrollOffsetY;
            _textArea.ScrollOffsetY = 0f;
            _textAreaBaselineLayoutRebuilds = _textArea.CachedLayoutRebuildCount;

            _markdownView = BuildMarkdownView(theme);
            _markdownView.Measure(new MacSize(MarkdownWidth, MarkdownHeight));
            _markdownView.Arrange(new MacRect(0f, 0f, MarkdownWidth, MarkdownHeight));
            _canvas.ResetFrameState();
            _canvas.Clear(MacColor.White);
            _markdownView.Render(_canvas);
            _markdownMaxScroll = _markdownView.MaxScrollOffsetY;
            _markdownBaselineLayoutRebuilds = _markdownView.LayoutRebuildCount;

            _genieSourceImage = CreateGenieSourceImage(GenieWindowWidth, GenieWindowHeight);
            _genieGeometry = MacGenieMeshCalculator.ComputeOverlayGeometry(
                new MacRect(160f, 24f, GenieWindowWidth, GenieWindowHeight),
                new MacRect(448f, 480f, 64f, 24f),
                MacDockEdge.Bottom,
                padding: 12f);

            int overlayWidth = Math.Max(1, (int)Math.Ceiling(_genieGeometry.OverlayBounds.Width));
            int overlayHeight = Math.Max(1, (int)Math.Ceiling(_genieGeometry.OverlayBounds.Height));
            var genieInfo = new SKImageInfo(overlayWidth, overlayHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            _genieSurface = SKSurface.Create(genieInfo)
                ?? throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Failed to allocate Genie software SKSurface ({0}x{1}).",
                        overlayWidth,
                        overlayHeight));

            _genieSession = new MacGenieRenderSession();
            SKCanvas genieWarmCanvas = _genieSurface.Canvas;
            genieWarmCanvas.Clear(SKColors.Transparent);
            _genieSession.RenderFrameToCanvas(
                genieWarmCanvas,
                _genieSourceImage,
                _genieGeometry,
                MacWindowMinimizeEffect.Genie,
                GenieProgress,
                GenieMeshCols,
                GenieMeshRows,
                drawShadow: true);
            genieWarmCanvas.Flush();

            _springs = BuildSprings(SpringCount);

            _dataGridScrollStep = 0;
            _textAreaScrollStep = 0;
            _markdownScrollStep = 0;
            _isInitialized = true;
        }
        catch
        {
            Cleanup();
            throw;
        }
    }

    /// <summary>
    /// Deterministically disposes all native Skia surfaces, images, canvases, and render sessions.
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _isInitialized = false;

        _genieSession?.Dispose();
        _genieSession = null;

        _genieSourceImage?.Dispose();
        _genieSourceImage = null;

        _genieSurface?.Dispose();
        _genieSurface = null;

        _canvas?.Dispose();
        _canvas = null;

        _surfaceHost?.Dispose();
        _surfaceHost = null;

        _dataGrid = null;
        _textArea = null;
        _markdownView = null;
        _springs = Array.Empty<SpringAnimation>();
    }

    /// <summary>
    /// Scrolls and renders one visible viewport frame of the 100,000-row virtualized <see cref="MacDataGrid"/>.
    /// </summary>
    [Benchmark]
    public int DataGrid_100kRows_ScrollAndRenderFrame()
    {
        SkiaMacCanvas canvas = _canvas
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");
        MacDataGrid grid = _dataGrid
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");

        int step = _dataGridScrollStep = (_dataGridScrollStep + 1) & 63;
        float targetOffset = _dataGridMaxScroll * (step / 63f);

        grid.ScrollOffsetY = targetOffset;
        canvas.ResetFrameState();
        canvas.Clear(MacColor.White);
        grid.Render(canvas);
        return grid.LastRenderedRowCount;
    }

    /// <summary>
    /// Scrolls and renders one viewport frame of the 200-line wrapped <see cref="MacTextArea"/> using its cached layout.
    /// </summary>
    [Benchmark]
    public long TextArea_200Lines_CachedLayoutScrollRender()
    {
        SkiaMacCanvas canvas = _canvas
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");
        MacTextArea textArea = _textArea
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");

        int step = _textAreaScrollStep = (_textAreaScrollStep + 1) & 31;
        float targetOffset = _textAreaMaxScroll * (step / 31f);

        textArea.ScrollOffsetY = targetOffset;
        canvas.ResetFrameState();
        canvas.Clear(MacColor.White);
        textArea.Render(canvas);
        return textArea.CachedLayoutRebuildCount;
    }

    /// <summary>
    /// Scrolls and renders one viewport frame of the 200-block <see cref="MacMarkdownView"/> using its cached document layout.
    /// </summary>
    [Benchmark]
    public long MarkdownView_200Blocks_CachedLayoutScrollRender()
    {
        SkiaMacCanvas canvas = _canvas
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");
        MacMarkdownView markdownView = _markdownView
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");

        int step = _markdownScrollStep = (_markdownScrollStep + 1) & 31;
        float targetOffset = _markdownMaxScroll * (step / 31f);

        markdownView.ScrollTo(targetOffset);
        canvas.ResetFrameState();
        canvas.Clear(MacColor.White);
        markdownView.Render(canvas);
        return markdownView.LayoutRebuildCount;
    }

    /// <summary>
    /// Renders a single Genie minimize frame at <c>progress = 0.45f</c> through <see cref="MacGenieRenderSession"/>.
    /// </summary>
    [Benchmark]
    public int GenieEffect_RenderSession_SingleFrame()
    {
        SKSurface surface = _genieSurface
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");
        SKImage sourceImage = _genieSourceImage
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");
        MacGenieRenderSession session = _genieSession
            ?? throw new InvalidOperationException("Setup() must be called before running benchmarks.");

        SKCanvas skCanvas = surface.Canvas;
        skCanvas.Clear(SKColors.Transparent);
        session.RenderFrameToCanvas(
            skCanvas,
            sourceImage,
            _genieGeometry,
            MacWindowMinimizeEffect.Genie,
            GenieProgress,
            GenieMeshCols,
            GenieMeshRows,
            drawShadow: true);
        skCanvas.Flush();
        return sourceImage.Width;
    }

    /// <summary>
    /// Steps 128 active <see cref="SpringAnimation"/> instances forward by <c>1 / 120</c> second.
    /// </summary>
    [Benchmark]
    public double SpringAnimator_Tick128Springs()
    {
        SpringAnimation[] springs = _springs;
        if (springs.Length == 0)
        {
            throw new InvalidOperationException("Setup() must be called before running benchmarks.");
        }

        double checksum = 0.0;
        for (int i = 0; i < springs.Length; i++)
        {
            SpringAnimation spring = springs[i];
            if (!spring.Step(SpringStepSeconds))
            {
                // Reverse target once settled so repeated benchmark iterations continue exercising active RK4 steps.
                double nextTarget = spring.Target > 50.0 ? 0.0 : 100.0 + i;
                spring.SetTarget(nextTarget);
                spring.Step(SpringStepSeconds);
            }

            checksum += spring.Value;
        }

        return checksum;
    }

    /// <summary>
    /// Executes every benchmark method once, validates core virtualization and cache invariants,
    /// and returns a concise human-readable verification summary.
    /// </summary>
    public string RunSmokeVerification()
    {
        bool manageLifecycle = !_isInitialized;
        if (manageLifecycle)
        {
            Setup();
        }

        try
        {
            int renderedGridRows = DataGrid_100kRows_ScrollAndRenderFrame();
            long textAreaRebuilds = TextArea_200Lines_CachedLayoutScrollRender();
            long markdownRebuilds = MarkdownView_200Blocks_CachedLayoutScrollRender();
            int genieImageWidth = GenieEffect_RenderSession_SingleFrame();
            double springChecksum = SpringAnimator_Tick128Springs();

            if (_dataGrid is null || _dataGrid.ViewItems.Count != DataGridRowCount)
            {
                throw new InvalidOperationException("MacDataGrid did not materialize expected 100,000-row dataset.");
            }

            if (renderedGridRows <= 0 || renderedGridRows >= 45)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "MacDataGrid virtualization rendered unexpected row count: {0}.",
                        renderedGridRows));
            }

            if (_textArea is null || _textArea.LineCount != TextAreaLineCount)
            {
                throw new InvalidOperationException("MacTextArea did not load expected 200 lines.");
            }

            if (textAreaRebuilds != _textAreaBaselineLayoutRebuilds)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "MacTextArea rebuilt wrapped layout during scroll render ({0} -> {1}).",
                        _textAreaBaselineLayoutRebuilds,
                        textAreaRebuilds));
            }

            if (_markdownView is null || _markdownView.Blocks.Count < MarkdownSectionCount * 4)
            {
                throw new InvalidOperationException("MacMarkdownView did not parse expected 200 blocks.");
            }

            if (markdownRebuilds != _markdownBaselineLayoutRebuilds)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "MacMarkdownView rebuilt document layout during scroll render ({0} -> {1}).",
                        _markdownBaselineLayoutRebuilds,
                        markdownRebuilds));
            }

            if (genieImageWidth != GenieWindowWidth)
            {
                throw new InvalidOperationException(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Unexpected Genie source image width: {0}.",
                        genieImageWidth));
            }

            if (double.IsNaN(springChecksum) || double.IsInfinity(springChecksum))
            {
                throw new InvalidOperationException("SpringAnimation stepping produced non-finite checksum.");
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "gridRows={0}/100k, textAreaLines={1} (rebuilds={2}), markdownBlocks={3} (rebuilds={4}), genie={5}x{6}, springs={7} (sum={8:F2})",
                renderedGridRows,
                _textArea.LineCount,
                textAreaRebuilds,
                _markdownView.Blocks.Count,
                markdownRebuilds,
                genieImageWidth,
                GenieWindowHeight,
                _springs.Length,
                springChecksum);
        }
        finally
        {
            if (manageLifecycle)
            {
                Cleanup();
            }
        }
    }

    private static MacDataGrid BuildDataGrid(MacTheme theme)
    {
        string[] departments = { "Core Rendering", "Desktop Platform", "Typography", "Layout Engine" };
        string[] statuses = { "Healthy", "Active", "Queued", "Synced" };

        var items = new object[DataGridRowCount];
        for (int i = 0; i < DataGridRowCount; i++)
        {
            items[i] = new BenchmarkGridRow(
                idText: i.ToString(CultureInfo.InvariantCulture),
                name: "Task-" + i.ToString("D6", CultureInfo.InvariantCulture),
                department: departments[i & 3],
                status: statuses[(i >> 2) & 3],
                latencyText: ((i % 240) * 0.25 + 1.0).ToString("0.00 ms", CultureInfo.InvariantCulture));
        }

        var grid = new MacDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 30f,
            AlternatingRows = true,
            ShowGridLines = false,
            LocalTheme = theme
        };

        grid.AddColumn(new MacDataGridColumn("Id", "ID", width: 96f, MacTextAlignment.End)
        {
            ValueSelector = static o => ((BenchmarkGridRow)o).IdText
        });
        grid.AddColumn(new MacDataGridColumn("Name", "Name", width: 240f)
        {
            ValueSelector = static o => ((BenchmarkGridRow)o).Name
        });
        grid.AddColumn(new MacDataGridColumn("Department", "Department", width: 200f)
        {
            ValueSelector = static o => ((BenchmarkGridRow)o).Department
        });
        grid.AddColumn(new MacDataGridColumn("Status", "Status", width: 150f)
        {
            ValueSelector = static o => ((BenchmarkGridRow)o).Status
        });
        grid.AddColumn(new MacDataGridColumn("Latency", "Latency", width: 140f, MacTextAlignment.End)
        {
            ValueSelector = static o => ((BenchmarkGridRow)o).LatencyText
        });

        grid.SetItems(items);
        return grid;
    }

    private static MacTextArea BuildTextArea(MacTheme theme)
    {
        var sb = new StringBuilder(TextAreaLineCount * 128);
        for (int i = 1; i <= TextAreaLineCount; i++)
        {
            if (i > 1)
            {
                sb.Append('\n');
            }

            sb.Append("Line ");
            sb.Append(i.ToString(CultureInfo.InvariantCulture));
            sb.Append(": MacUI.Sharp cached wrapped-line layout and viewport culling keep multi-page 120Hz editor scrolling deterministic and smooth.");
        }

        return new MacTextArea
        {
            Width = TextAreaWidth,
            Height = TextAreaHeight,
            WordWrap = true,
            ShowLineNumbers = true,
            LocalTheme = theme,
            Text = sb.ToString()
        };
    }

    private static MacMarkdownView BuildMarkdownView(MacTheme theme)
    {
        var sb = new StringBuilder(MarkdownSectionCount * 512);
        for (int i = 1; i <= MarkdownSectionCount; i++)
        {
            string idx = i.ToString(CultureInfo.InvariantCulture);

            sb.Append("## Section ").Append(idx).Append(" — Skia Rendering API\n\n");
            sb.Append("Paragraph ").Append(idx)
              .Append(" validates **bold**, *italic*, `SkiaMacCanvas.DrawText`, and [MacUI.Sharp](https://xiaobai-lethe.github.io/MacUI.Sharp/) inline spans under cached document layout.\n\n");
            sb.Append("> Blockquote ").Append(idx)
              .Append(": Viewport culling skips offscreen blocks so scrolling stays O(visible) with zero redundant layout rebuilds.\n\n");

            if ((i & 1) == 0)
            {
                sb.Append("```csharp\n");
                sb.Append("using var host = SkiaSurfaceHost.CreateSoftware(960, 540);\n");
                sb.Append("view.ScrollTo(").Append(idx).Append("0f);\n");
                sb.Append("```\n\n");
            }
            else
            {
                sb.Append("- Item A").Append(idx).Append(": Incremental paragraph wrapping\n");
                sb.Append("- Item B").Append(idx).Append(": Cached block geometry & hit-testing\n\n");
            }
        }

        return new MacMarkdownView(sb.ToString())
        {
            LocalTheme = theme
        };
    }

    private static SKImage CreateGenieSourceImage(int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info)
            ?? throw new InvalidOperationException(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Failed to allocate source window SKSurface ({0}x{1}).",
                    width,
                    height));

        SKCanvas canvas = surface.Canvas;
        canvas.Clear(new SKColor(246, 248, 252, 255));

        using var titleBarPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(232, 236, 244, 255)
        };
        canvas.DrawRect(SKRect.Create(0f, 0f, width, 36f), titleBarPaint);

        using var trafficPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };
        trafficPaint.Color = new SKColor(255, 95, 87, 255);
        canvas.DrawCircle(20f, 18f, 6f, trafficPaint);
        trafficPaint.Color = new SKColor(254, 188, 46, 255);
        canvas.DrawCircle(40f, 18f, 6f, trafficPaint);
        trafficPaint.Color = new SKColor(40, 200, 64, 255);
        canvas.DrawCircle(60f, 18f, 6f, trafficPaint);

        using var sidebarPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(238, 241, 248, 255)
        };
        canvas.DrawRect(SKRect.Create(0f, 36f, 168f, height - 36f), sidebarPaint);

        using var cardPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(255, 255, 255, 255)
        };
        using var accentPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(10, 132, 255, 255)
        };

        for (int row = 0; row < 4; row++)
        {
            float top = 56f + row * 82f;
            canvas.DrawRoundRect(SKRect.Create(188f, top, width - 208f, 68f), 12f, 12f, cardPaint);
            canvas.DrawRoundRect(SKRect.Create(204f, top + 16f, 36f, 36f), 8f, 8f, accentPaint);
        }

        canvas.Flush();
        return surface.Snapshot()
            ?? throw new InvalidOperationException("Failed to snapshot source window SKImage for Genie benchmark.");
    }

    private static SpringAnimation[] BuildSprings(int count)
    {
        SpringParameters[] presets =
        {
            MacSprings.Snappy,
            MacSprings.Smooth,
            MacSprings.Bouncy,
            MacSprings.Gentle
        };

        var springs = new SpringAnimation[count];
        for (int i = 0; i < count; i++)
        {
            var spring = new SpringAnimation(presets[i & 3], initialValue: 0.0);
            spring.SetTarget(100.0 + i);
            springs[i] = spring;
        }

        return springs;
    }

    private sealed class BenchmarkGridRow
    {
        public BenchmarkGridRow(string idText, string name, string department, string status, string latencyText)
        {
            IdText = idText;
            Name = name;
            Department = department;
            Status = status;
            LatencyText = latencyText;
        }

        public string IdText { get; }
        public string Name { get; }
        public string Department { get; }
        public string Status { get; }
        public string LatencyText { get; }
    }
}
