using System.Globalization;
using BenchmarkDotNet.Attributes;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Benchmarks;

/// <summary>
/// BenchmarkDotNet suite covering V0.6-RC2/RC3 Liquid Glass optical refraction, 9-slice cached shadows,
/// zero-allocation squircle path building, cached SF-style icon glyphs, full vector SVG rendering,
/// and offscreen vector SVG/PDF export.
/// </summary>
[MemoryDiagnoser]
public class LiquidGlassAndVectorBenchmarks
{
    private const int SurfaceWidth = 640;
    private const int SurfaceHeight = 420;

    private const string SampleSvgXml = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 240 240" width="240" height="240">
          <defs>
            <linearGradient id="accentStroke" x1="0%" y1="0%" x2="100%" y2="0%">
              <stop offset="0%" stop-color="#0A84FF" />
              <stop offset="50%" stop-color="#BF5AF2" />
              <stop offset="100%" stop-color="#FF375F" />
            </linearGradient>
            <linearGradient id="ringFill" x1="0%" y1="0%" x2="0%" y2="100%">
              <stop offset="0%" stop-color="#5AC8FA" stop-opacity="0.88" />
              <stop offset="100%" stop-color="#007AFF" stop-opacity="0.95" />
            </linearGradient>
            <clipPath id="medallionClip">
              <circle cx="120" cy="120" r="100" />
            </clipPath>
          </defs>
          <path fill-rule="evenodd" fill="url(#ringFill)" d="M 32 32 H 208 V 208 H 32 Z M 72 72 H 168 V 168 H 72 Z" />
          <g clip-path="url(#medallionClip)">
            <path fill="none" stroke="url(#accentStroke)" stroke-width="6" stroke-dasharray="12 6 4 6" stroke-linecap="round" stroke-linejoin="round" d="M 16 120 C 56 44, 100 196, 140 120 C 172 60, 200 164, 224 120" />
            <path fill="none" stroke="url(#accentStroke)" stroke-width="3.5" stroke-dasharray="8 4" stroke-linecap="butt" stroke-linejoin="bevel" d="M 28 164 L 84 92 L 136 154 L 212 76" />
          </g>
        </svg>
        """;

    private SkiaSurfaceHost? _surfaceHost;
    private SkiaMacCanvas? _canvas;
    private SKPath? _scratchPath;

    private bool _previousRefractionEnabled;
    private float _previousRefractionStrength;
    private bool _savedRefractionConfig;

    private MacRect _surfaceRect;
    private MacRect _glassCardRect;
    private MacCornerRadius _glassCardRadius;
    private MacLinearGradientBrush? _backdropGradientBrush;
    private MacBackdropBlurStyle? _backdropBlurStyle;

    private MacRect[] _shadowCardRects = Array.Empty<MacRect>();
    private MacCornerRadius _cardCornerRadius;
    private MacBoxShadow _cardBoxShadow;
    private MacSolidBrush? _cardFillBrush;
    private MacColor _cardBorderColor;
    private MacColor _cardCanvasBackground;

    private SKRect[] _squircleRects = Array.Empty<SKRect>();
    private MacCornerRadius[] _squircleRadii = Array.Empty<MacCornerRadius>();

    private MacIconGlyph[] _iconGlyphs = Array.Empty<MacIconGlyph>();
    private MacRect[] _iconBounds = Array.Empty<MacRect>();
    private MacColor _iconColor;

    private MacSvgDocument? _svgDocument;
    private MacRect _svgDestRect;

    private MacVectorPath? _badgeRingPath;
    private MacVectorPath? _waveformPath;
    private MacSize _exportCardSize;
    private MacCornerRadius _exportCardRadius;
    private MacLinearGradientBrush? _exportCardFill;
    private MacColor _exportCardBorder;
    private MacSolidBrush? _exportBadgeFill;
    private MacStrokeStyle? _exportWaveformStrokeStyle;
    private MacColor _exportFallbackStrokeColor;
    private MacRect _exportGlyphRect;
    private MacColor _exportGlyphColor;
    private MacPdfMetadata? _exportPdfMetadata;
    private Action<IMacCanvas, MacSize>? _exportDrawCallback;

    [GlobalSetup]
    public void Setup()
    {
        if (_surfaceHost is not null || _canvas is not null || _scratchPath is not null)
        {
            Cleanup();
        }

        _previousRefractionEnabled = MacConfig.LiquidGlassRefractionEnabled;
        _previousRefractionStrength = MacConfig.LiquidGlassRefractionStrength;
        _savedRefractionConfig = true;
        MacConfig.LiquidGlassRefractionEnabled = true;
        MacConfig.LiquidGlassRefractionStrength = 0.65f;

        _surfaceHost = SkiaSurfaceHost.CreateSoftware(SurfaceWidth, SurfaceHeight);
        _surfaceHost.ApplyPerformanceMode(MacPerformanceMode.Balanced);
        _canvas = _surfaceHost.CreateCanvas();
        _scratchPath = new SKPath();

        _surfaceRect = new MacRect(0f, 0f, SurfaceWidth, SurfaceHeight);
        _glassCardRect = new MacRect(64f, 48f, 512f, 300f);
        _glassCardRadius = new MacCornerRadius(20f);
        _backdropGradientBrush = new MacLinearGradientBrush(
            new MacPoint(0f, 0f),
            new MacPoint(1f, 1f),
            new[]
            {
                new MacGradientStop(0f, MacColor.FromRgb(16, 44, 96)),
                new MacGradientStop(0.55f, MacColor.FromRgb(48, 34, 110)),
                new MacGradientStop(1f, MacColor.FromRgb(86, 28, 92))
            });
        _backdropBlurStyle = new MacBackdropBlurStyle(
            BlurRadius: 24f,
            TintColor: MacColor.FromArgb(148, 24, 34, 54),
            SpecularBorderColor: MacColor.FromArgb(145, 130, 205, 255),
            BorderThickness: 1f,
            NoiseOpacity: 0.025f,
            TopSpecularHighlight: MacColor.FromArgb(95, 255, 255, 255));

        _shadowCardRects = new[]
        {
            new MacRect(24f, 20f, 120f, 72f),
            new MacRect(164f, 20f, 180f, 92f),
            new MacRect(364f, 20f, 248f, 108f),
            new MacRect(24f, 148f, 152f, 116f),
            new MacRect(196f, 148f, 210f, 140f),
            new MacRect(426f, 148f, 186f, 230f)
        };
        _cardCornerRadius = new MacCornerRadius(12f);
        _cardBoxShadow = new MacBoxShadow(
            OffsetX: 0f,
            OffsetY: 6f,
            BlurRadius: 14f,
            Spread: 0f,
            Color: MacColor.FromArgb(135, 0, 0, 0),
            IsInset: false);
        _cardFillBrush = new MacSolidBrush(MacColor.White);
        _cardBorderColor = MacColor.FromArgb(38, 0, 0, 0);
        _cardCanvasBackground = MacColor.FromRgb(245, 246, 250);

        _squircleRects = new[]
        {
            SKRect.Create(0f, 0f, 320f, 180f),
            SKRect.Create(16f, 12f, 240f, 136f),
            SKRect.Create(8f, 8f, 180f, 96f),
            SKRect.Create(0f, 0f, 140f, 40f),
            SKRect.Create(12f, 20f, 160f, 32f),
            SKRect.Create(4f, 4f, 48f, 48f),
            SKRect.Create(0f, 0f, 280f, 120f),
            SKRect.Create(10f, 10f, 220f, 84f),
            SKRect.Create(24f, 16f, 96f, 28f),
            SKRect.Create(0f, 0f, 420f, 260f)
        };
        _squircleRadii = new[]
        {
            new MacCornerRadius(20f),
            new MacCornerRadius(16f),
            new MacCornerRadius(14f),
            new MacCornerRadius(10f),
            new MacCornerRadius(999f),
            new MacCornerRadius(12f),
            new MacCornerRadius(18f, 18f, 0f, 0f),
            new MacCornerRadius(20f, 8f, 20f, 8f),
            new MacCornerRadius(6f),
            new MacCornerRadius(24f, 24f, 12f, 12f)
        };

        _iconGlyphs = new[]
        {
            MacIconGlyph.Overview,
            MacIconGlyph.Sparkles,
            MacIconGlyph.Sliders,
            MacIconGlyph.Layers,
            MacIconGlyph.Bell,
            MacIconGlyph.Search,
            MacIconGlyph.Sun,
            MacIconGlyph.Moon,
            MacIconGlyph.Settings,
            MacIconGlyph.Folder,
            MacIconGlyph.Check,
            MacIconGlyph.Close,
            MacIconGlyph.Plus,
            MacIconGlyph.Minus,
            MacIconGlyph.ChevronRight,
            MacIconGlyph.Info,
            MacIconGlyph.Warning,
            MacIconGlyph.Shield,
            MacIconGlyph.Palette,
            MacIconGlyph.Home,
            MacIconGlyph.Compass,
            MacIconGlyph.FileCode,
            MacIconGlyph.Download,
            MacIconGlyph.Upload,
            MacIconGlyph.Play,
            MacIconGlyph.Camera,
            MacIconGlyph.Mail,
            MacIconGlyph.HeartFilled,
            MacIconGlyph.StarFilled,
            MacIconGlyph.BookmarkFilled,
            MacIconGlyph.Terminal,
            MacIconGlyph.Rocket
        };

        _iconBounds = new MacRect[_iconGlyphs.Length];
        for (int i = 0; i < _iconGlyphs.Length; i++)
        {
            int col = i & 7;
            int row = i >> 3;
            _iconBounds[i] = new MacRect(40f + (col * 64f), 48f + (row * 72f), 24f, 24f);
        }

        _iconColor = MacColor.FromRgb(28, 32, 42);

        _svgDocument = MacSvgDocument.Parse(SampleSvgXml);
        _svgDestRect = new MacRect(160f, 50f, 320f, 320f);

        _badgeRingPath = new MacVectorPath { FillRule = MacPathFillRule.EvenOdd }
            .MoveTo(22f, 30f)
            .LineTo(70f, 30f)
            .LineTo(70f, 78f)
            .LineTo(22f, 78f)
            .Close()
            .MoveTo(34f, 42f)
            .LineTo(58f, 42f)
            .LineTo(58f, 66f)
            .LineTo(34f, 66f)
            .Close();

        _waveformPath = new MacVectorPath()
            .MoveTo(84f, 92f)
            .CubicTo(106f, 44f, 134f, 118f, 158f, 70f)
            .CubicTo(176f, 36f, 198f, 96f, 218f, 58f);

        _exportCardSize = new MacSize(240f, 140f);
        _exportCardRadius = new MacCornerRadius(16f);
        _exportCardFill = MacLinearGradientBrush.Vertical(
            MacColor.FromRgb(24, 34, 58),
            MacColor.FromRgb(14, 20, 36));
        _exportCardBorder = MacColor.FromArgb(120, 130, 195, 255);
        _exportBadgeFill = new MacSolidBrush(MacColor.FromRgb(10, 132, 255));
        _exportWaveformStrokeStyle = new MacStrokeStyle(
            Width: 3f,
            Cap: MacStrokeCap.Round,
            Join: MacStrokeJoin.Round,
            MiterLimit: 4f,
            DashPattern: new[] { 8f, 4f },
            DashPhase: 0f,
            Brush: MacLinearGradientBrush.Horizontal(
                MacColor.FromRgb(90, 200, 250),
                MacColor.FromRgb(191, 90, 242)));
        _exportFallbackStrokeColor = MacColor.FromRgb(90, 200, 250);
        _exportGlyphRect = new MacRect(190f, 20f, 24f, 24f);
        _exportGlyphColor = MacColor.FromRgb(235, 242, 255);
        _exportPdfMetadata = new MacPdfMetadata
        {
            Title = "MacUI.Sharp Vector Card",
            Author = "MacUI.Sharp Benchmarks",
            Subject = "V0.6-RC4 Vector SVG and PDF Export",
            Keywords = "macui,vector,svg,pdf",
            Creator = "MacUI.Sharp",
            RasterDpi = 144f
        };
        _exportDrawCallback = DrawExportVectorCard;

        // Warm one-time SkSL compilation, 9-slice shadow patch, and canonical glyph caches outside measurement.
        _ = SkiaLiquidGlassShader.IsAvailable;
        _canvas.Clear(_cardCanvasBackground);
        _canvas.DrawShadow(_shadowCardRects[0], _cardCornerRadius, _cardBoxShadow, squircle: true);
        for (int i = 0; i < _iconGlyphs.Length; i++)
        {
            MacGlyphPaths.DrawGlyph(_canvas, _iconGlyphs[i], _iconBounds[i], _iconColor, strokeWidth: 1.65f);
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _canvas?.Dispose();
        _canvas = null;

        _surfaceHost?.Dispose();
        _surfaceHost = null;

        _scratchPath?.Dispose();
        _scratchPath = null;

        if (_savedRefractionConfig)
        {
            MacConfig.LiquidGlassRefractionEnabled = _previousRefractionEnabled;
            MacConfig.LiquidGlassRefractionStrength = _previousRefractionStrength;
            _savedRefractionConfig = false;
        }
    }

    [Benchmark]
    public int LiquidGlass_DrawBackdropBlur_OpticalRefraction()
    {
        SkiaMacCanvas canvas = _canvas!;
        canvas.DrawRect(_surfaceRect, _backdropGradientBrush);
        canvas.DrawBackdropBlur(_glassCardRect, _glassCardRadius, _backdropBlurStyle!, squircle: true);
        return SkiaLiquidGlassShader.IsAvailable ? 1 : 0;
    }

    [Benchmark]
    public int Shadow_NineSliceCached_MultiSizeCards()
    {
        SkiaMacCanvas canvas = _canvas!;
        MacRect[] cards = _shadowCardRects;
        canvas.Clear(_cardCanvasBackground);

        for (int i = 0; i < cards.Length; i++)
        {
            MacRect card = cards[i];
            canvas.DrawShadow(card, _cardCornerRadius, _cardBoxShadow, squircle: true);
            canvas.DrawRoundRect(card, _cardCornerRadius, _cardFillBrush, _cardBorderColor, 1f, squircle: true);
        }

        return cards.Length;
    }

    [Benchmark]
    public int SquirclePathBuilder_BuildInto_ZeroAlloc()
    {
        SKPath scratch = _scratchPath!;
        SKRect[] rects = _squircleRects;
        MacCornerRadius[] radii = _squircleRadii;
        int totalPoints = 0;

        for (int i = 0; i < rects.Length; i++)
        {
            SquirclePathBuilder.BuildInto(scratch, rects[i], radii[i]);
            totalPoints += scratch.PointCount;
        }

        return totalPoints;
    }

    [Benchmark]
    public int IconGlyph_Draw32CachedIcons()
    {
        SkiaMacCanvas canvas = _canvas!;
        MacIconGlyph[] glyphs = _iconGlyphs;
        MacRect[] bounds = _iconBounds;

        for (int i = 0; i < glyphs.Length; i++)
        {
            MacGlyphPaths.DrawGlyph(canvas, glyphs[i], bounds[i], _iconColor, strokeWidth: 1.65f);
        }

        return glyphs.Length;
    }

    [Benchmark]
    public int SvgDocument_RenderClipPathAndDashedGradient()
    {
        SkiaMacCanvas canvas = _canvas!;
        MacSvgDocument document = _svgDocument!;
        document.Render(canvas, _svgDestRect);
        return document.ElementCount;
    }

    [Benchmark]
    public int SnapshotExporter_RenderSvgAndPdf()
    {
        Action<IMacCanvas, MacSize> draw = _exportDrawCallback!;
        byte[] svgBytes = SkiaSnapshotExporter.RenderToSvgBytes(_exportCardSize, draw);
        byte[] pdfBytes = SkiaSnapshotExporter.RenderToPdfBytes(_exportCardSize, draw, _exportPdfMetadata);
        return svgBytes.Length + pdfBytes.Length;
    }

    public string RunSmokeVerification()
    {
        bool initializedLocally = _surfaceHost is null || _canvas is null || _scratchPath is null;
        if (initializedLocally)
        {
            Setup();
        }

        try
        {
            int glassResult = LiquidGlass_DrawBackdropBlur_OpticalRefraction();
            long nineSliceHitsBefore = SkiaShadowBitmapCache.Shared.NineSliceHitCount;
            int shadowCards = Shadow_NineSliceCached_MultiSizeCards();
            long nineSliceHitsDelta = SkiaShadowBitmapCache.Shared.NineSliceHitCount - nineSliceHitsBefore;
            int squirclePoints = SquirclePathBuilder_BuildInto_ZeroAlloc();
            int drawnIcons = IconGlyph_Draw32CachedIcons();
            int svgElements = SvgDocument_RenderClipPathAndDashedGradient();
            int exportBytes = SnapshotExporter_RenderSvgAndPdf();

            if (shadowCards != 6 || nineSliceHitsDelta < 5)
            {
                throw new InvalidOperationException(
                    $"Expected 6 multi-size shadow cards hitting 9-slice cache (cards={shadowCards}, nineSliceHitsDelta={nineSliceHitsDelta}).");
            }

            if (squirclePoints <= 0)
            {
                throw new InvalidOperationException("SquirclePathBuilder.BuildInto produced an empty path.");
            }

            if (drawnIcons != 32)
            {
                throw new InvalidOperationException($"Expected 32 icon glyphs drawn, got {drawnIcons}.");
            }

            if (svgElements <= 0)
            {
                throw new InvalidOperationException("MacSvgDocument rendered zero vector elements.");
            }

            if (exportBytes <= 256)
            {
                throw new InvalidOperationException($"Expected non-empty SVG and PDF export bytes, got {exportBytes}.");
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "glassSksl={0}, shadowCards={1} (9sliceHits=+{2}), squirclePts={3}, icons={4}, svgEls={5}, exportBytes={6}",
                glassResult,
                shadowCards,
                nineSliceHitsDelta,
                squirclePoints,
                drawnIcons,
                svgElements,
                exportBytes);
        }
        finally
        {
            if (initializedLocally)
            {
                Cleanup();
            }
        }
    }

    private void DrawExportVectorCard(IMacCanvas canvas, MacSize size)
    {
        canvas.DrawRoundRect(
            new MacRect(8f, 8f, size.Width - 16f, size.Height - 16f),
            _exportCardRadius,
            _exportCardFill,
            _exportCardBorder,
            1f,
            squircle: true);

        MacVectorPath? badgeRing = _badgeRingPath;
        if (badgeRing is not null)
        {
            canvas.DrawPath(badgeRing, _exportBadgeFill);
        }

        MacVectorPath? waveform = _waveformPath;
        if (waveform is not null)
        {
            if (canvas is IMacVectorCanvas vectorCanvas)
            {
                vectorCanvas.DrawPath(waveform, fill: null, strokeStyle: _exportWaveformStrokeStyle);
            }
            else
            {
                canvas.DrawPath(waveform, fill: null, stroke: _exportFallbackStrokeColor, strokeWidth: 3f, roundCap: true);
            }
        }

        MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.Sparkles, _exportGlyphRect, _exportGlyphColor, strokeWidth: 1.6f);
    }
}
