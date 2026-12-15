using System.Globalization;
using System.Text;
using MacNotes;
using MacNotes.Models;
using MacNotes.Services;
using MacNotes.ViewModels;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using SkiaSharp;

namespace MacUI.Sharp.AotSmoke;

public static class Program
{
    private static readonly byte[] PngMagicHeader = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    [STAThread]
    public static int Main(string[] args)
    {
        if (args != null)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("Usage: MacUI.Sharp.AotSmoke [--smoke-verify]");
                    return 0;
                }

                if (!string.Equals(arg, "--smoke-verify", StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine($"AOT_SMOKE_FAIL unrecognized argument: {arg}");
                    return 2;
                }
            }
        }

        try
        {
            return RunSmokeVerification();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"AOT_SMOKE_FAIL {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static int RunSmokeVerification()
    {
        // 1. Reflection-free desktop platform registration (Win32 on Windows, X11/Wayland on Linux).
        MacDesktopApp.EnsurePlatformRegistered();

        // 2. Built-in AOT-safe icon catalog discovery & lookup.
        IReadOnlyList<MacIconMetadata> allIcons = MacIconCatalog.All;
        Ensure(allIcons.Count >= 340, $"Expected MacIconCatalog.All.Count >= 340, actual {allIcons.Count}.");
        Ensure(
            MacIconCatalog.TryParse("Search", out MacIconGlyph searchGlyph) && searchGlyph == MacIconGlyph.Search,
            "MacIconCatalog.TryParse(\"Search\") failed.");
        Ensure(MacIconCatalog.Search("search").Count > 0, "MacIconCatalog.Search(\"search\") returned empty.");

        // 3. Safe multi-monitor screen query (works cleanly on headless CI runners too).
        try
        {
            IReadOnlyList<MacScreenInfo> screens = MacScreen.AllScreens;
            if (screens.Count > 0)
            {
                _ = screens[0].LogicalSize;
                _ = MacScreen.PrimaryScreen.DeviceName;
            }
        }
        catch
        {
            // Headless environments without a display server may fail native screen probes; ignore safely.
        }

        // 4. MVVM ViewModel + MacBindingScope + MacTextField + MacAsyncRelayCommand + MacForm / MacFormField.
        var viewModel = new SmokeViewModel();
        var bindingScope = new MacBindingScope();

        var headerLabel = new MacLabel("MacUI.Sharp NativeAOT 液态玻璃渲染API验收", MacTypographyRole.Title3);
        var statusLabel = new MacLabel(string.Empty, MacTypographyRole.Subheadline);
        var nameInput = new MacTextField("输入项目名称 / Enter project name");

        nameInput
            .BindText(
                viewModel,
                nameof(SmokeViewModel.DisplayName),
                vm => vm.DisplayName,
                (vm, value) => vm.DisplayName = value)
            .DisposeWith(bindingScope);

        statusLabel
            .BindText(viewModel, nameof(SmokeViewModel.Status), vm => vm.Status)
            .DisposeWith(bindingScope);

        Ensure(bindingScope.Count == 2, $"Expected 2 active subscriptions in MacBindingScope, actual {bindingScope.Count}.");

        nameInput.Text = "MacUI.Sharp 液态玻璃 NativeAOT";
        Ensure(
            string.Equals(viewModel.DisplayName, "MacUI.Sharp 液态玻璃 NativeAOT", StringComparison.Ordinal),
            "Two-way MacTextField binding did not synchronize back to SmokeViewModel.");

        int asyncCommandExecutions = 0;
        var verifyCommand = new MacAsyncRelayCommand(async (CancellationToken ct) =>
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            Interlocked.Increment(ref asyncCommandExecutions);
            viewModel.Status = "已验证 NativeAOT Ready · CJK + Latin 清晰排版";
        });

        verifyCommand.ExecuteAsync().GetAwaiter().GetResult();
        Ensure(asyncCommandExecutions == 1 && !verifyCommand.IsRunning, "MacAsyncRelayCommand did not complete cleanly.");
        Ensure(
            statusLabel.Text.Contains("NativeAOT", StringComparison.Ordinal),
            "One-way MacLabel binding did not update from MacAsyncRelayCommand.");

        var submitButton = new MacPushButton("执行验证 / Verify", MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Check,
            Command = verifyCommand
        };

        var nameField = new MacFormField(
            "项目名称 / Project Name",
            nameInput,
            isRequired: true,
            validator: () => string.IsNullOrWhiteSpace(nameInput.Text)
                ? MacValidationResult.Error("项目名称不能为空 / Project name is required.")
                : MacValidationResult.Success,
            hint: "支持中文 CJK 与 Latin 混排及零反射表单校验");

        int formSubmittedCount = 0;
        var form = new MacForm(spacing: 8f)
            .AddField(nameField)
            .BindSubmitButton(submitButton);
        form.Submitted += () => formSubmittedCount++;

        MacValidationResult validationResult = form.ValidateAll();
        Ensure(validationResult.IsValid && form.IsValid, "MacForm validation failed unexpectedly.");
        Ensure(form.TrySubmit() && formSubmittedCount == 1, "MacForm.TrySubmit did not succeed.");

        // 5. MacTransform2D forward + inverse transform verification and attachment to visual tree.
        MacTransform2D translation = MacTransform2D.FromTranslation(10f, 5f);
        var origin = new MacPoint(0f, 0f);
        MacPoint transformed = translation.TransformPoint(new MacPoint(20f, 30f), origin);
        Ensure(
            Math.Abs(transformed.X - 30f) < 0.01f && Math.Abs(transformed.Y - 35f) < 0.01f,
            $"Unexpected MacTransform2D translation result: ({transformed.X}, {transformed.Y}).");
        Ensure(
            translation.TryInverseTransformPoint(transformed, origin, out MacPoint roundTrip) &&
            Math.Abs(roundTrip.X - 20f) < 0.01f &&
            Math.Abs(roundTrip.Y - 30f) < 0.01f,
            "MacTransform2D inverse transform round-trip failed.");

        statusLabel.RenderTransform = translation;

        // 6. Reflection-free AOT-safe MacDataGrid with explicit ValueSelector delegates.
        var grid = new MacDataGrid
        {
            Height = 148f,
            ShowSummaryRow = true
        };
        grid.AddColumn(new MacDataGridColumn("module", "模块 / Module", 180f)
        {
            ValueSelector = static item => item is SmokeGridRow row ? row.Module : string.Empty,
            SummarySelector = static items => $"共 {items.Count} 项"
        });
        grid.AddColumn(new MacDataGridColumn("renderer", "渲染API / Renderer", 210f)
        {
            ValueSelector = static item => item is SmokeGridRow row ? row.Renderer : string.Empty
        });
        grid.AddColumn(new MacDataGridColumn("status", "状态 / Status", 130f, MacTextAlignment.End)
        {
            ValueSelector = static item => item is SmokeGridRow row ? row.Status : string.Empty
        });

        grid.SetItems(new object[]
        {
            new SmokeGridRow("SkiaSharp", "Skia + HarfBuzz 渲染API", "通过 / OK"),
            new SmokeGridRow("LiquidGlass", "液态玻璃 & 超椭圆圆角", "通过 / OK"),
            new SmokeGridRow("NativeAOT", "零反射 AOT 裁剪发布", "通过 / OK")
        });
        grid.SortBy("module", MacSortDirection.Ascending);
        Ensure(grid.ViewItems.Count == 3, $"Expected 3 MacDataGrid view items, actual {grid.ViewItems.Count}.");

        // 7. Compose MacScrollViewer + MacWindowRoot via MacDesktopApp without opening an OS window loop.
        var contentStack = new MacStackPanel(MacOrientation.Vertical, spacing: 10f)
        {
            Padding = new MacThickness(16f)
        }.AddRange(
            headerLabel,
            statusLabel,
            form,
            submitButton,
            grid);

        var scrollViewer = new MacScrollViewer
        {
            Content = contentStack,
            SmoothScrolling = false
        };

        MacWindowRoot root = MacDesktopApp.Create()
            .UseTitle("AOT Smoke")
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseContent(scrollViewer)
            .BuildRoot(registerGlobalContext: false);

        // 8. Render real 640x400 @ 2x Retina PNG proving libSkiaSharp + libHarfBuzzSharp CJK/Latin shaping under NativeAOT.
        var logicalSize = new MacSize(640f, 400f);
        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            logicalSize,
            dpiScale: 2f,
            (canvas, size) => root.RenderToCanvas(canvas, size));

        Ensure(pngBytes.Length > 4096, $"Expected PNG byte length > 4096, actual {pngBytes.Length}.");
        for (int i = 0; i < PngMagicHeader.Length; i++)
        {
            Ensure(
                pngBytes[i] == PngMagicHeader[i],
                $"Invalid PNG header byte at index {i}: expected 0x{PngMagicHeader[i]:X2}, got 0x{pngBytes[i]:X2}.");
        }

        // 9. Exercise MacDataObject + MacDragDropManager against the arranged visual tree.
        MacDataObject dragData = MacDataObject.FromText("MacUI.Sharp AOT 拖拽载荷 / Drag Payload");
        dragData.SetData("application/x-macui-aot-smoke", "ok");
        Ensure(dragData.ContainsFormat(MacDataFormats.Text), "MacDataObject missing text format.");
        Ensure(
            string.Equals(dragData.GetData<string>("application/x-macui-aot-smoke"), "ok", StringComparison.Ordinal),
            "MacDataObject custom payload mismatch.");
        MacDataObject clonedData = dragData.Clone();
        Ensure(
            string.Equals(clonedData.Text, dragData.Text, StringComparison.Ordinal),
            "MacDataObject.Clone did not preserve text payload.");

        MacDragDropManager dragDrop = root.DragDropManager;
        bool dragStarted = false;
        bool dragCancelled = false;
        dragDrop.DragStarted += () => dragStarted = true;
        dragDrop.DragCancelled += () => dragCancelled = true;
        dragDrop.BeginDrag(
            source: nameInput,
            data: dragData,
            allowedEffects: MacDragDropEffects.Copy | MacDragDropEffects.Move,
            startPosition: new MacPoint(80f, 120f),
            previewLabel: "AOT 拖拽预览");
        Ensure(dragDrop.IsDragging && dragStarted, "MacDragDropManager failed to begin drag session.");
        _ = dragDrop.UpdateDrag(root, new MacPoint(160f, 180f));
        dragDrop.CancelDrag();
        Ensure(!dragDrop.IsDragging && dragCancelled, "MacDragDropManager failed to cancel drag session.");

        // 10. Verify deterministic MacBindingScope disposal.
        bindingScope.Dispose();
        Ensure(bindingScope.IsDisposed && bindingScope.Count == 0, "MacBindingScope failed to dispose cleanly.");

        // 11-14. Validate Series 0.6 hot paths under NativeAOT & Trimming.
        (int webpLength, int svgLength, int pdfLength, int bidiRunCount) = VerifySeries06HotPaths();

        // 15-17. Validate Series 0.7 platform protocol & parity hot paths under NativeAOT & Trimming.
        (int wlIfaces, int imeClauseCount, int incrChunkCount) = VerifySeries07HotPaths();

        // 18-21. Validate Series 0.8 core engine, enterprise controls, RC3 widgets & full accessibility under NativeAOT.
        (int a11yNodes, int virtualChildNodes, int uiaFragments, int atspiNodes, int patternChecks) = VerifySeries08HotPaths();

        // 22. Validate Series 0.9 RC1 headless UI testing SDK & built-in F12 DevTools under NativeAOT.
        int propCount = VerifySeries09HeadlessAndDevTools();

        // 23. Validate Series 0.9 RC4 MacFrameworkInfo metadata & MacNotes real-world MVVM desktop app under NativeAOT.
        string frameworkVersion = VerifySeries09MacNotesAndFrameworkInfo();

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"AOT_SMOKE_OK bytes={pngBytes.Length} icons={allIcons.Count} webp={webpLength} svg={svgLength} pdf={pdfLength} bidi={bidiRunCount} wl={wlIfaces} ime={imeClauseCount} incr={incrChunkCount} a11y={a11yNodes} vnodes={virtualChildNodes} uia={uiaFragments} atspi={atspiNodes} patterns={patternChecks} headless=ok devtools={propCount} macnotes=ok framework={frameworkVersion}"));
        return 0;
    }

    private static (int WebpBytes, int SvgChars, int PdfBytes, int BiDiRuns) VerifySeries06HotPaths()
    {
        // 11. Series 0.6 Unicode BiDi (UAX #9) + Extended Grapheme Cluster (UAX #29).
        const string bidiSample = "Hello مرحبا 2026";
        Ensure(
            MacUnicodeBiDi.ContainsRtlCharacters(bidiSample),
            "MacUnicodeBiDi.ContainsRtlCharacters failed on mixed RTL sample.");
        Ensure(
            MacUnicodeBiDi.DetectParagraphDirection(bidiSample) == MacFlowDirection.LeftToRight,
            "MacUnicodeBiDi.DetectParagraphDirection expected LeftToRight for Latin-led mixed sample.");

        IReadOnlyList<MacBiDiRun> bidiRuns = MacUnicodeBiDi.ResolveVisualRuns(bidiSample);
        Ensure(bidiRuns.Count == 3, $"Expected 3 visual BiDi runs for \"{bidiSample}\", actual {bidiRuns.Count}.");
        bool hasRtlRun = false;
        int coveredBiDiLength = 0;
        for (int i = 0; i < bidiRuns.Count; i++)
        {
            MacBiDiRun run = bidiRuns[i];
            Ensure(run.VisualOrderIndex == i, $"BiDi run visual index mismatch at {i}: got {run.VisualOrderIndex}.");
            coveredBiDiLength += run.Length;
            if (run.IsRightToLeft)
            {
                hasRtlRun = true;
            }
        }
        Ensure(
            hasRtlRun && coveredBiDiLength == bidiSample.Length,
            $"BiDi run validation failed: hasRtl={hasRtlRun}, covered={coveredBiDiLength}/{bidiSample.Length}.");

        const string familyEmoji = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466"; // 👨‍👩‍👧‍👦
        int nextClusterEnd = MacGraphemeCluster.GetNextClusterEnd(familyEmoji, 0);
        Ensure(
            nextClusterEnd == familyEmoji.Length,
            $"Expected MacGraphemeCluster.GetNextClusterEnd for ZWJ family emoji == {familyEmoji.Length}, actual {nextClusterEnd}.");
        Ensure(
            MacGraphemeCluster.GetPreviousClusterStart(familyEmoji, familyEmoji.Length) == 0,
            "Expected MacGraphemeCluster.GetPreviousClusterStart for ZWJ family emoji == 0.");
        MacGraphemeSlice emojiSlice = MacGraphemeCluster.NextSlice(familyEmoji, 0);
        Ensure(
            emojiSlice.Length == familyEmoji.Length &&
            emojiSlice.ContainsEmojiPresentation &&
            emojiSlice.ContainsZwj,
            "MacGraphemeCluster.NextSlice did not classify ZWJ family emoji cluster accurately.");

        // 12. Series 0.6 MacRichTextBlock, MacSvgDocument (evenodd + clipPath + stroke-dasharray),
        //     MacDrawingSurface, IMacVectorCanvas, and SkiaSnapshotExporter (WebP + SVG + PDF).
        var richFormatted = new MacFormattedText()
            .Append("Series 0.6 ")
            .AppendBold("RichText ")
            .AppendItalic("BiDi ")
            .Append("مرحبا 2026 ")
            .AppendCode("NativeAOT", background: MacColor.FromRgba(120, 120, 128, 0.16))
            .Append(" ")
            .AppendLink("Docs", "https://example.com", MacColor.FromHex("#0A84FF"));
        Ensure(!richFormatted.IsEmpty && richFormatted.Spans.Count == 7, "MacFormattedText span setup failed.");

        var richTextBlock = new MacRichTextBlock(richFormatted)
        {
            Width = 300f,
            Padding = new MacThickness(6f)
        };
        MacSize richMeasured = richTextBlock.Measure(new MacSize(300f, 120f));
        Ensure(
            richMeasured.Width > 0f && richMeasured.Height > 0f,
            $"MacRichTextBlock.Measure returned invalid size ({richMeasured.Width}, {richMeasured.Height}).");
        richTextBlock.Arrange(new MacRect(10f, 10f, 300f, Math.Max(40f, richMeasured.Height)));

        const string series06SvgXml = """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="100" height="100">
              <defs>
                <linearGradient id="aotGrad" x1="0%" y1="0%" x2="100%" y2="0%">
                  <stop offset="0%" stop-color="#FF3B30" />
                  <stop offset="100%" stop-color="#007AFF" />
                </linearGradient>
                <clipPath id="aotClip">
                  <circle cx="50" cy="50" r="42" />
                </clipPath>
              </defs>
              <path fill-rule="evenodd" fill="#007AFF" d="M 10 10 H 90 V 90 H 10 Z M 32 32 H 68 V 68 H 32 Z" />
              <path clip-path="url(#aotClip)" fill="none" stroke="url(#aotGrad)" stroke-width="4" stroke-dasharray="6 3" stroke-linecap="round" stroke-linejoin="bevel" d="M 8 50 L 92 50" />
            </svg>
            """;
        MacSvgDocument svgDoc = MacSvgDocument.Parse(series06SvgXml);
        Ensure(
            svgDoc.ElementCount >= 2 && svgDoc.GradientCount == 1,
            $"MacSvgDocument.Parse produced unexpected counts: elements={svgDoc.ElementCount}, gradients={svgDoc.GradientCount}.");

        int drawingSurfaceCalls = 0;
        double observedSurfaceElapsed = -1.0;
        var drawingSurface = new MacDrawingSurface
        {
            Width = 120f,
            Height = 80f,
            CornerRadius = new MacCornerRadius(14f),
            Background = new MacSolidBrush(MacColor.FromRgba(28, 28, 30, 0.9)),
            OnDraw = (canvas, bounds) =>
            {
                drawingSurfaceCalls++;
                canvas.DrawEllipse(bounds.Deflate(12f), new MacSolidBrush(MacColor.FromHex("#34C759")));
            },
            OnAnimatedDraw = (_, _, elapsed) => observedSurfaceElapsed = elapsed
        };
        drawingSurface.StepAnimation(0.25);
        drawingSurface.Measure(new MacSize(120f, 80f));
        drawingSurface.Arrange(new MacRect(190f, 80f, 120f, 80f));

        var vectorClipPath = new MacVectorPath { FillRule = MacPathFillRule.EvenOdd };
        vectorClipPath
            .MoveTo(10f, 70f).LineTo(170f, 70f).LineTo(170f, 170f).LineTo(10f, 170f).Close()
            .MoveTo(70f, 100f).LineTo(110f, 100f).LineTo(110f, 140f).LineTo(70f, 140f).Close();

        var vectorStrokePath = new MacVectorPath();
        vectorStrokePath
            .MoveTo(20f, 82f)
            .LineTo(150f, 82f)
            .QuadTo(160f, 120f, 142f, 158f)
            .LineTo(24f, 158f)
            .Close();

        var vectorStrokeStyle = new MacStrokeStyle(
            Width: 3f,
            Cap: MacStrokeCap.Round,
            Join: MacStrokeJoin.Bevel,
            MiterLimit: 4f,
            DashPattern: new[] { 6f, 3f },
            DashPhase: 1f,
            Brush: MacLinearGradientBrush.Horizontal(MacColor.FromHex("#FF9500"), MacColor.FromHex("#AF52DE")));

        bool exercisedVectorCanvas = false;
        byte[] webpBytes = SkiaSnapshotExporter.RenderToEncodedBytes(
            new MacSize(320f, 180f),
            dpiScale: 1f,
            MacImageExportFormat.Webp,
            quality: 80,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.FromHex("#F5F5F7"));
                richTextBlock.Render(canvas);
                svgDoc.Render(canvas, new MacRect(10f, 74f, 92f, 92f));
                drawingSurface.Render(canvas);

                if (canvas is IMacVectorCanvas vectorCanvas)
                {
                    exercisedVectorCanvas = true;
                    canvas.Save();
                    vectorCanvas.ClipPath(vectorClipPath);
                    vectorCanvas.SaveLayer(0.8f, MacBlendMode.Multiply);
                    vectorCanvas.ConcatMatrix(MacMatrix2D.CreateSkewX(10f));
                    vectorCanvas.DrawPath(
                        vectorStrokePath,
                        new MacSolidBrush(MacColor.FromRgba(10, 132, 255, 0.30)),
                        vectorStrokeStyle);
                    canvas.Restore();
                    canvas.Restore();
                }
            });

        Ensure(exercisedVectorCanvas, "SkiaMacCanvas did not expose IMacVectorCanvas during WebP render.");
        Ensure(
            drawingSurfaceCalls == 1 && Math.Abs(observedSurfaceElapsed - 0.25) < 0.0001,
            $"MacDrawingSurface render check failed: calls={drawingSurfaceCalls}, elapsed={observedSurfaceElapsed}.");
        Ensure(webpBytes.Length > 32, $"Expected WebP byte length > 32, actual {webpBytes.Length}.");
        Ensure(
            string.Equals(Encoding.ASCII.GetString(webpBytes, 0, 4), "RIFF", StringComparison.Ordinal) &&
            string.Equals(Encoding.ASCII.GetString(webpBytes, 8, 4), "WEBP", StringComparison.Ordinal),
            "Invalid WebP RIFF/WEBP header returned by SkiaSnapshotExporter.RenderToEncodedBytes.");

        var vectorExportSize = new MacSize(200f, 110f);
        string svgMarkup = SkiaSnapshotExporter.RenderToSvgString(
            vectorExportSize,
            (canvas, size) => DrawSeries06VectorCard(canvas, size, svgDoc));
        Ensure(
            svgMarkup.Contains("<svg", StringComparison.Ordinal) &&
            svgMarkup.Contains("</svg>", StringComparison.Ordinal),
            "SkiaSnapshotExporter.RenderToSvgString did not produce valid <svg>...</svg> markup.");

        var pdfMetadata = new MacPdfMetadata
        {
            Title = "MacUI.Sharp Series 0.6 NativeAOT Smoke",
            Author = "MacUI.Sharp",
            Subject = "Vector PDF Verification",
            RasterDpi = 144f
        };
        byte[] pdfBytes = SkiaSnapshotExporter.RenderToPdfBytes(
            vectorExportSize,
            (canvas, size) => DrawSeries06VectorCard(canvas, size, svgDoc),
            pdfMetadata);
        Ensure(pdfBytes.Length > 256, $"Expected PDF byte length > 256, actual {pdfBytes.Length}.");
        string pdfAscii = Encoding.ASCII.GetString(pdfBytes);
        Ensure(
            pdfAscii.StartsWith("%PDF-", StringComparison.Ordinal) &&
            pdfAscii.Contains("%%EOF", StringComparison.Ordinal),
            "SkiaSnapshotExporter.RenderToPdfBytes did not produce valid %PDF-...%%EOF bytes.");

        // 13. Series 0.6 SkSL Liquid Glass refraction rim shader compilation & deterministic disposal.
        using (SKShader? zeroStrengthRim = SkiaLiquidGlassShader.TryCreateRefractionRimShader(
            SKRect.Create(0f, 0f, 160f, 96f),
            cornerRadius: 16f,
            strength: 0f,
            isDark: false,
            accentHint: MacColor.FromHex("#0A84FF")))
        {
            Ensure(
                zeroStrengthRim is null,
                "SkiaLiquidGlassShader.TryCreateRefractionRimShader should return null when strength == 0.");
        }

        using (SKShader? rimShader = SkiaLiquidGlassShader.TryCreateRefractionRimShader(
            SKRect.Create(0f, 0f, 160f, 96f),
            cornerRadius: 16f,
            strength: 1.0f,
            isDark: true,
            accentHint: MacColor.FromHex("#0A84FF")))
        {
            if (rimShader is null)
            {
                Ensure(
                    !SkiaLiquidGlassShader.IsAvailable,
                    "SkiaLiquidGlassShader.IsAvailable was true yet TryCreateRefractionRimShader returned null.");
            }
        }

        // 14. Series 0.6 Skia shared caches: gradient shader cache, 9-slice shadow bitmap cache, and image retirement trim.
        SkiaGradientShaderCache gradientCache = SkiaResourceCaches.SharedGradientShaderCache;
        MacLinearGradientBrush cachedLinearBrush = MacLinearGradientBrush.Horizontal(
            MacColor.FromHex("#0A84FF"),
            MacColor.FromHex("#5E5CE6"));
        var gradientBounds = new MacRect(0f, 0f, 160f, 48f);

        Ensure(
            gradientCache.TryAcquireLinear(gradientBounds, cachedLinearBrush, out GradientShaderLease linearLease1),
            "SkiaResourceCaches.SharedGradientShaderCache.TryAcquireLinear failed.");
        using (linearLease1)
        {
            Ensure(linearLease1.IsValid && linearLease1.Shader is not null, "Linear GradientShaderLease was invalid.");
        }

        long gradientHitsBefore = gradientCache.HitCount;
        Ensure(
            gradientCache.TryAcquireLinear(gradientBounds, cachedLinearBrush, out GradientShaderLease linearLease2),
            "SkiaResourceCaches.SharedGradientShaderCache.TryAcquireLinear failed on cached lookup.");
        using (linearLease2)
        {
            Ensure(linearLease2.IsValid && linearLease2.Shader is not null, "Cached linear GradientShaderLease was invalid.");
        }

        var cachedRadialBrush = new MacRadialGradientBrush(
            new MacPoint(0.5f, 0.5f),
            0.5f,
            new[]
            {
                new MacGradientStop(0f, MacColor.White),
                new MacGradientStop(1f, MacColor.FromHex("#0A84FF"))
            });
        Ensure(
            gradientCache.TryAcquireRadial(gradientBounds, cachedRadialBrush, out GradientShaderLease radialLease),
            "SkiaResourceCaches.SharedGradientShaderCache.TryAcquireRadial failed.");
        using (radialLease)
        {
            Ensure(radialLease.IsValid && radialLease.Shader is not null, "Radial GradientShaderLease was invalid.");
        }

        Ensure(
            gradientCache.HitCount > gradientHitsBefore && gradientCache.Count >= 2,
            $"SharedGradientShaderCache verification failed: hitsBefore={gradientHitsBefore}, hitsAfter={gradientCache.HitCount}, count={gradientCache.Count}.");

        var nineSliceShadow = new MacBoxShadow(0f, 4f, 12f, 0f, MacColor.FromArgb(110, 0, 0, 0));
        bool acquiredNineSlice = SkiaShadowBitmapCache.Shared.TryAcquireNineSliceShadow(
            new MacCornerRadius(12f),
            nineSliceShadow,
            squircle: true,
            dpiScale: 2f,
            out SkiaShadowBitmapCache.ShadowBitmapLease shadowLease,
            out SKRectI centerSlice,
            out SKRect ninePatchInset);
        Ensure(acquiredNineSlice, "SkiaShadowBitmapCache.Shared.TryAcquireNineSliceShadow failed.");
        using (shadowLease)
        {
            Ensure(
                shadowLease.IsValid &&
                shadowLease.Image is not null &&
                centerSlice.Width > 0 &&
                centerSlice.Height > 0 &&
                ninePatchInset.Left > 0f &&
                ninePatchInset.Top > 0f &&
                ninePatchInset.Right > 0f &&
                ninePatchInset.Bottom > 0f,
                "SkiaShadowBitmapCache 9-slice lease or patch geometry was invalid.");
        }

        Ensure(
            SkiaShadowBitmapCache.Shared.NineSliceEntryCount > 0,
            "Expected SkiaShadowBitmapCache.Shared.NineSliceEntryCount > 0.");

        MacImageSource decodedWebpSource = MacImageSource.FromBytes(webpBytes, "aot-smoke.webp", maxDecodeWidth: 160, maxDecodeHeight: 90);
        bool decodedCachedImage = SkiaImageCache.Shared.WithDecodedImage(
            decodedWebpSource,
            static image =>
            {
                Ensure(image.Width > 0 && image.Height > 0, "SkiaImageCache decoded image had non-positive dimensions.");
            });
        Ensure(decodedCachedImage, "SkiaImageCache.Shared.WithDecodedImage failed for WebP snapshot.");
        SkiaImageCache.TrimExpiredRetirements();
        SkiaResourceCaches.TrimExpiredRetirements();

        return (webpBytes.Length, svgMarkup.Length, pdfBytes.Length, bidiRuns.Count);
    }

    private static (int WaylandInterfaces, int ImeClauses, int IncrChunks) VerifySeries07HotPaths()
    {
        // 15. Series 0.7 RC1 — Linux Native Wayland protocol descriptors, fractional scale, URI-list,
        //     UTF-16/UTF-8 IME offsets, simulated multi-monitor outputs, and virtual-clock key repeat.
        Ensure(
            WaylandNative.SupportsInteractiveSurfaceProtocol,
            "WaylandNative.SupportsInteractiveSurfaceProtocol expected true.");
        Ensure(
            WaylandNative.TryValidateAllProtocolInterfaces(out int wlIfaces) && wlIfaces >= 32,
            $"WaylandNative.TryValidateAllProtocolInterfaces failed: count={wlIfaces} (expected >= 32).");

        float wlScale150 = WaylandProtocolExtensions.FractionalScaleToFloat(180u);
        Ensure(
            Math.Abs(wlScale150 - 1.5f) < 0.0001f,
            $"Expected WaylandProtocolExtensions.FractionalScaleToFloat(180u) == 1.5f, actual {wlScale150}.");

        const string wlUriList =
            "# Wayland AOT drop\r\n" +
            "file:///home/user/My%20Doc.txt\r\n" +
            "file://localhost/tmp/%E6%96%87%E6%A1%A3.md\r\n" +
            "https://example.com/ignored.txt\r\n";
        IReadOnlyList<string> wlPaths = WaylandProtocolExtensions.ParseUriListToLocalPaths(wlUriList);
        Ensure(
            wlPaths.Count == 2 &&
            string.Equals(wlPaths[0], "/home/user/My Doc.txt", StringComparison.Ordinal) &&
            string.Equals(wlPaths[1], "/tmp/\u6587\u6863.md", StringComparison.Ordinal),
            $"WaylandProtocolExtensions.ParseUriListToLocalPaths produced unexpected count={wlPaths.Count}.");

        // "A" (1B, idx 0), "中" (3B, idx 1), "🚀" (4B, idx 2..3), "Z" (1B, idx 4) => total 9 UTF-8 bytes
        const string wlImeSample = "A\u4E2D\U0001F680Z";
        int utf8AtEmoji = WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(wlImeSample, 2);
        int utf8MidSurrogate = WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(wlImeSample, 3);
        int utf8AfterEmoji = WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(wlImeSample, 4);
        Ensure(
            utf8AtEmoji == 4 &&
            utf8MidSurrogate == 4 &&
            utf8AfterEmoji == 8 &&
            WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(wlImeSample, 8) == 4,
            $"WaylandProtocolExtensions UTF-16/UTF-8 offset check failed: atEmoji={utf8AtEmoji}, mid={utf8MidSurrogate}, after={utf8AfterEmoji}.");

        using (var wlOutputManager = new WaylandOutputManager())
        {
            int wlOutputsChangedCount = 0;
            wlOutputManager.OutputsChanged += () => wlOutputsChangedCount++;

            wlOutputManager.RegisterSimulatedOutput(new WaylandOutputInfo(
                globalName: 10u,
                name: "DP-1",
                description: "Primary 4K HiDPI",
                x: 0,
                y: 0,
                physicalWidthPx: 3840,
                physicalHeightPx: 2160,
                integerScale: 2,
                fractionalScale: 1.5f,
                refreshRateHz: 144f,
                isPrimary: true));

            wlOutputManager.RegisterSimulatedOutput(new WaylandOutputInfo(
                globalName: 20u,
                name: "HDMI-A-1",
                description: "Secondary 1080p",
                x: 3840,
                y: 0,
                physicalWidthPx: 1920,
                physicalHeightPx: 1080,
                integerScale: 1,
                fractionalScale: 0f,
                refreshRateHz: 60f,
                isPrimary: false));

            Ensure(
                wlOutputsChangedCount == 2 &&
                wlOutputManager.GetOutputsSnapshot().Count == 2 &&
                Math.Abs(wlOutputManager.GetHighestRefreshRateHz() - 144f) < 0.01f &&
                Math.Abs(wlOutputManager.GetMaxEffectiveScale() - 1.5f) < 0.01f,
                "WaylandOutputManager simulated output state mismatch.");

            var wlScreenProvider = new WaylandScreenProvider(wlOutputManager);
            IReadOnlyList<MacScreenInfo> wlScreens = wlScreenProvider.GetAllScreens();
            Ensure(
                wlScreenProvider.HasOutputs &&
                wlScreens.Count == 2 &&
                string.Equals(wlScreens[0].DeviceName, "DP-1", StringComparison.Ordinal) &&
                wlScreens[0].IsPrimary &&
                Math.Abs(wlScreens[0].DpiScale - 1.5f) < 0.001f &&
                wlScreens[0].RefreshRateHz == 144,
                "WaylandScreenProvider.GetAllScreens mismatch for simulated outputs.");

            var fakeWlSurface = new IntPtr(0x2002);
            wlScreenProvider.AssociateWindowOutput(fakeWlSurface, 20u);
            MacScreenInfo? associatedScreen = wlScreenProvider.GetScreenFromWindow(fakeWlSurface);
            MacScreenInfo? secondaryAtPoint = wlScreenProvider.GetScreenFromPoint(new MacPoint(4000f, 500f));
            Ensure(
                associatedScreen is not null &&
                string.Equals(associatedScreen.DeviceName, "HDMI-A-1", StringComparison.Ordinal) &&
                secondaryAtPoint is not null &&
                string.Equals(secondaryAtPoint.DeviceName, "HDMI-A-1", StringComparison.Ordinal),
                "WaylandScreenProvider window/point lookup mismatch.");
            wlScreenProvider.DisassociateWindow(fakeWlSurface);
        }

        long virtualClockMs = 1000L;
        var repeatController = new WaylandKeyRepeatController(() => virtualClockMs);
        Ensure(
            !repeatController.IsRepeatingKeyActive &&
            repeatController.GetNextRepeatDelayMs() == int.MaxValue,
            "WaylandKeyRepeatController idle state check failed.");

        repeatController.Configure(ratePerSecond: 25, delayMs: 300); // 40 ms repeat period
        repeatController.OnKeyPressed(rawKeycode: 30u, MacKey.A, "a", MacKeyModifiers.None);
        Ensure(
            repeatController.IsRepeatingKeyActive &&
            repeatController.GetNextRepeatDelayMs() == 300,
            "WaylandKeyRepeatController active key press scheduling failed.");

        int repeatEmitCount = 0;
        MacKey lastRepeatedKey = MacKey.Unknown;
        MacKeyModifiers lastRepeatedMods = MacKeyModifiers.None;

        virtualClockMs = 1299L;
        Ensure(
            repeatController.Step((k, _, m) => { repeatEmitCount++; lastRepeatedKey = k; lastRepeatedMods = m; }) == 0,
            "WaylandKeyRepeatController emitted prematurely before initial delay.");

        virtualClockMs = 1300L;
        Ensure(
            repeatController.Step((k, _, m) => { repeatEmitCount++; lastRepeatedKey = k; lastRepeatedMods = m; }) == 1 &&
            repeatEmitCount == 1 &&
            lastRepeatedKey == MacKey.A &&
            repeatController.GetNextRepeatDelayMs() == 40,
            "WaylandKeyRepeatController initial repeat step failed.");

        repeatController.UpdateModifiers(MacKeyModifiers.Shift);
        virtualClockMs = 1380L;
        Ensure(
            repeatController.Step((k, _, m) => { repeatEmitCount++; lastRepeatedKey = k; lastRepeatedMods = m; }) == 2 &&
            repeatEmitCount == 3 &&
            lastRepeatedMods == MacKeyModifiers.Shift,
            "WaylandKeyRepeatController cadence & modifier update check failed.");

        repeatController.OnKeyReleased(rawKeycode: 30u);
        Ensure(
            !repeatController.IsRepeatingKeyActive &&
            repeatController.GetNextRepeatDelayMs() == int.MaxValue,
            "WaylandKeyRepeatController release cleanup failed.");

        // 16. Series 0.7 RC2 — Win32 CJK IME clause parsing, Precision Touchpad wheel scaling,
        //     CF_HTML round-trip codec, HiDPI tray menu clamping, and perceptual accent mapping.
        const string imeComposition = "\u6771\u4EAC\u5929\u6C17\u3088";
        byte[] imeAttrs =
        {
            Win32Native.ATTR_CONVERTED,
            Win32Native.ATTR_CONVERTED,
            Win32Native.ATTR_TARGET_CONVERTED,
            Win32Native.ATTR_TARGET_CONVERTED,
            Win32Native.ATTR_INPUT
        };
        int[] imeClauses = { 0, 2, 4, 5 };
        IReadOnlyList<MacImeClauseSpan> parsedImeClauses = Win32Window.ParseImeCompositionClauses(
            imeComposition,
            imeAttrs,
            imeClauses);
        Ensure(
            parsedImeClauses.Count == 3 &&
            parsedImeClauses[0] == new MacImeClauseSpan(0, 2, MacImeClauseAttribute.Converted) &&
            parsedImeClauses[1] == new MacImeClauseSpan(2, 2, MacImeClauseAttribute.TargetConverted) &&
            parsedImeClauses[2] == new MacImeClauseSpan(4, 1, MacImeClauseAttribute.Input),
            $"Win32Window.ParseImeCompositionClauses failed: count={parsedImeClauses.Count}.");

        var (wheelDiscrete, wheelDiscreteTouchpad) = Win32Window.ComputeWin32WheelScroll(120, 6, isHorizontal: false);
        var (wheelPrecision, wheelPrecisionTouchpad) = Win32Window.ComputeWin32WheelScroll(30, 3, isHorizontal: true);
        Ensure(
            Math.Abs(wheelDiscrete - 2f) < 0.0001f &&
            !wheelDiscreteTouchpad &&
            Math.Abs(wheelPrecision - (-0.25f)) < 0.0001f &&
            wheelPrecisionTouchpad,
            $"Win32Window.ComputeWin32WheelScroll mismatch: discrete={wheelDiscrete}/{wheelDiscreteTouchpad}, precision={wheelPrecision}/{wheelPrecisionTouchpad}.");

        const string cfHtmlSource = "<p><strong>MacUI.Sharp</strong> \u6E32\u67D3API \U0001F680</p>";
        byte[] cfHtmlBytes = Win32OleDragDrop.BuildCfHtmlPayload(cfHtmlSource, "https://example.com/macui");
        string? cfHtmlParsed = Win32OleDragDrop.ParseCfHtmlFragment(cfHtmlBytes);
        Ensure(
            cfHtmlBytes.Length > 0 &&
            cfHtmlBytes[cfHtmlBytes.Length - 1] == 0 &&
            string.Equals(cfHtmlParsed, cfHtmlSource, StringComparison.Ordinal),
            $"Win32OleDragDrop CF_HTML round-trip mismatch: parsed=\"{cfHtmlParsed}\".");

        MacPoint clampedTrayPt = Win32TrayIcon.ComputeClampedTrayMenuPoint(
            new MacPoint(1890f, 1030f),
            new MacRect(0f, 0f, 1920f, 1040f),
            new MacSize(220f, 180f));
        Ensure(
            Math.Abs(clampedTrayPt.X - 1700f) < 0.01f &&
            Math.Abs(clampedTrayPt.Y - 860f) < 0.01f,
            $"Win32TrayIcon.ComputeClampedTrayMenuPoint mismatch: ({clampedTrayPt.X}, {clampedTrayPt.Y}).");

        Ensure(
            Win32SystemThemeProvider.MapWindowsAccentToMacAccent(MacColor.FromRgb(0, 120, 215)) == MacAccentColor.Blue &&
            Win32SystemThemeProvider.MapWindowsAccentToMacAccent(MacColor.FromRgb(232, 17, 35)) == MacAccentColor.Red &&
            Win32SystemThemeProvider.MapWindowsAccentToMacAccent(MacColor.FromRgb(16, 124, 16)) == MacAccentColor.Green &&
            Win32SystemThemeProvider.MapWindowsAccentToMacAccent(MacColor.FromRgb(128, 128, 128)) == MacAccentColor.Graphite,
            "Win32SystemThemeProvider.MapWindowsAccentToMacAccent classification mismatch.");

        // 17. Series 0.7 RC3 — Linux X11 XInput2 smooth scroll, Group-0 shortcut resolution,
        //     outbound INCR clipboard chunking, XRandR refresh-rate calculation, KDE kdeglobals
        //     theme parsing, and D-Bus SNI ARGB32 network-order icon swizzling.
        var smoothScroll = new X11SmoothScrollTracker();
        smoothScroll.RegisterScrollValuator(deviceId: 10, valuatorNumber: 3, isHorizontal: false, increment: 15.0, isTouchpad: true);
        var scrollBase = smoothScroll.ProcessValuatorSample(deviceId: 10, valuatorNumber: 3, rawValue: 100.0);
        var scrollStep = smoothScroll.ProcessValuatorSample(deviceId: 10, valuatorNumber: 3, rawValue: 103.75);
        var scrollSpike = smoothScroll.ProcessValuatorSample(deviceId: 10, valuatorNumber: 3, rawValue: 2000.0);
        Ensure(
            !scrollBase.HasDelta &&
            scrollStep.HasDelta &&
            Math.Abs(scrollStep.DeltaY - (-0.25f)) < 0.0001f &&
            scrollStep.IsPrecisionTouchpad &&
            !scrollSpike.HasDelta,
            "X11SmoothScrollTracker baseline/delta/spike check failed.");
        smoothScroll.ResetValuatorHistory();
        smoothScroll.Clear();

        const ulong xkCyrillicEs = 0x06D3UL; // physical 'c' (X11 keycode 54)
        Ensure(
            X11KeyboardLayoutHelper.ResolveShortcutKey(54u, xkCyrillicEs, 'c', MacKeyModifiers.Control) == MacKey.C &&
            X11KeyboardLayoutHelper.ResolveShortcutKey(54u, xkCyrillicEs, 0UL, MacKeyModifiers.Control) == MacKey.C &&
            X11KeyboardLayoutHelper.ResolveShortcutKey(54u, xkCyrillicEs, 'c', MacKeyModifiers.None) == MacKey.Unknown,
            "X11KeyboardLayoutHelper.ResolveShortcutKey Cyrillic shortcut fallback check failed.");

        byte[] largeClipboardPayload = new byte[700 * 1024];
        for (int i = 0; i < largeClipboardPayload.Length; i++)
            largeClipboardPayload[i] = unchecked((byte)((i * 31 + 17) & 0xFF));

        IReadOnlyList<byte[]> incrChunks = X11Clipboard.SplitIntoIncrChunks(largeClipboardPayload);
        Ensure(
            incrChunks.Count == 3 &&
            incrChunks[0].Length == X11Clipboard.IncrThresholdBytes &&
            incrChunks[1].Length == X11Clipboard.IncrThresholdBytes &&
            incrChunks[2].Length == (700 * 1024) - (2 * X11Clipboard.IncrThresholdBytes),
            $"X11Clipboard.SplitIntoIncrChunks mismatch: chunks={incrChunks.Count}.");

        byte[] reassembledIncr = X11XdndManager.AssembleIncrChunks(incrChunks, largeClipboardPayload.Length);
        Ensure(
            reassembledIncr.Length == largeClipboardPayload.Length &&
            reassembledIncr[0] == largeClipboardPayload[0] &&
            reassembledIncr[reassembledIncr.Length - 1] == largeClipboardPayload[largeClipboardPayload.Length - 1],
            "X11Clipboard INCR chunk reassembly mismatch.");

        int hz60 = X11ScreenProvider.ComputeModeRefreshRateHz(148_500_000UL, hTotal: 2200, vTotal: 1125, modeFlags: 0u);
        int hz144 = X11ScreenProvider.ComputeModeRefreshRateHz(325_080_000UL, hTotal: 2080, vTotal: 1085, modeFlags: 0u);
        int hzInterlaced = X11ScreenProvider.ComputeModeRefreshRateHz(74_250_000UL, hTotal: 2200, vTotal: 1125, modeFlags: X11Native.RR_Interlace);
        Ensure(
            hz60 == 60 && hz144 == 144 && hzInterlaced == 60,
            $"X11ScreenProvider.ComputeModeRefreshRateHz mismatch: hz60={hz60}, hz144={hz144}, interlaced={hzInterlaced}.");

        const string kdeDarkIni = "[Colors:Window]\nBackgroundNormal=35,38,41\n[General]\nColorScheme=BreezeLight\n";
        const string kdeLightIni = "[Colors:Window]\nBackgroundNormal=239,240,241\n";
        Ensure(
            LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode(kdeDarkIni) == MacThemeMode.Dark &&
            LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode(kdeLightIni) == MacThemeMode.Light,
            "LinuxSystemThemeProvider.ParseKdeGlobalsThemeMode mismatch.");

        byte[] trayBgra =
        {
            0x11, 0x22, 0x33, 0xFF,
            0xAA, 0xBB, 0xCC, 0x80
        };
        byte[] traySniArgb = LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder(trayBgra, width: 2, height: 1);
        Ensure(
            traySniArgb.Length == 8 &&
            traySniArgb[0] == 0xFF && traySniArgb[1] == 0x33 && traySniArgb[2] == 0x22 && traySniArgb[3] == 0x11 &&
            traySniArgb[4] == 0x80 && traySniArgb[5] == 0xCC && traySniArgb[6] == 0xBB && traySniArgb[7] == 0xAA,
            "LinuxTrayIcon.EncodeBgraToSniArgb32NetworkOrder swizzle mismatch.");

        return (wlIfaces, parsedImeClauses.Count, incrChunks.Count);
    }

    private static (int A11yNodes, int VirtualChildNodes, int UiaFragments, int AtSpiNodes, int PatternChecks) VerifySeries08HotPaths()
    {
        // 18. Series 0.8 RC1 — Core Engine V1.0:
        //     MacRoutedEvent Tunnel/Bubble, MacElement.Opacity SaveLayer, MacStyleSheet,
        //     MacTheme.CreateCustom / CreateFromHex, MacStoryboard stepping, MacCanvas,
        //     MacGridSplitter, and MacUndoHistory.
        VerifySeries08CoreEngine();

        // 19. Series 0.8 RC2 — Enterprise DataGrid (freeze/star/filter/checkbox/TSV),
        //     MacTreeView (IsDescendantOf + reparent cycle guard), MacCodeEditor (Find/Replace),
        //     and MacSingleLineEditCore (grapheme-atomic edit + undo/redo + IME preedit).
        var entGrid = VerifySeries08EnterpriseDataGrid();
        var treeView = VerifySeries08TreeView();
        var codeEditor = VerifySeries08CodeEditor();
        VerifySeries08SingleLineEditCore();

        // 20. Series 0.8 RC3 — MacTooltipService + MacElement.Tooltip, MacWebView,
        //     MacDateTimePicker, MacTabStrip, MacCollectionView, MacChart (Gauge/Sparkline/Dual-Y),
        //     MacDockWorkspace (SaveLayoutJson/RestoreLayoutJson), MacPropertyGrid (BindTarget<T>),
        //     and MacMarkdownView (selection + syntax highlighting).
        VerifySeries08TooltipService();
        using var webView = VerifySeries08WebView();
        var dateTimePicker = VerifySeries08DateTimePicker();
        var tabStrip = VerifySeries08TabStrip();
        var collectionView = VerifySeries08CollectionView();
        (MacChart gaugeChart, MacChart sparkChart, MacChart dualYChart) = VerifySeries08Charts();
        var dockWorkspace = VerifySeries08DockWorkspace();
        var propertyGrid = VerifySeries08PropertyGrid();
        var markdownView = VerifySeries08MarkdownView();

        // 21. Series 0.8 RC4 — Full Accessibility:
        //     MacAccessibilityTreeBuilder (non-Custom roles, virtual child nodes on MacDataGrid/MacTabStrip,
        //     IMacAccessibilityPatternProvider actions), Win32AccessibilityProvider & LinuxAccessibilityBridge
        //     offline snapshot projections.
        return VerifySeries08Accessibility(
            entGrid,
            treeView,
            codeEditor,
            webView,
            dateTimePicker,
            tabStrip,
            collectionView,
            gaugeChart,
            sparkChart,
            dualYChart,
            dockWorkspace,
            propertyGrid,
            markdownView);
    }

    private static void VerifySeries08CoreEngine()
    {
        // 18a. MacRoutedEvent Tunnel / Bubble / Handled / handledEventsToo / Custom registration.
        var eventParent = new MacStackPanel(MacOrientation.Vertical, spacing: 4f);
        var eventChild = new MacPushButton("Routed Ping");
        eventParent.Add(eventChild);

        var routeTrace = new List<string>(6);
        Action<object, MacPointerRoutedEventArgs> parentTunnel = (_, e) =>
        {
            Ensure(e.Route == MacRoutingStrategy.Tunnel, "Expected Tunnel route on PreviewPointerPressed.");
            routeTrace.Add("tunnel:parent");
        };
        Action<object, MacPointerRoutedEventArgs> childTunnel = (_, _) => routeTrace.Add("tunnel:child");
        Action<object, MacPointerRoutedEventArgs> childBubble = (_, e) =>
        {
            Ensure(e.Route == MacRoutingStrategy.Bubble, "Expected Bubble route on PointerPressed.");
            routeTrace.Add("bubble:child");
            e.Handled = true;
        };
        Action<object, MacPointerRoutedEventArgs> parentBubbleSkipped = (_, _) => routeTrace.Add("bubble:parent-skipped");
        Action<object, MacPointerRoutedEventArgs> parentBubbleHandledToo = (_, _) => routeTrace.Add("bubble:parent-handled-too");

        eventParent.AddHandler(MacRoutedEvents.PreviewPointerPressed, parentTunnel);
        eventChild.AddHandler(MacRoutedEvents.PreviewPointerPressed, childTunnel);
        eventChild.AddHandler(MacRoutedEvents.PointerPressed, childBubble);
        eventParent.AddHandler(MacRoutedEvents.PointerPressed, parentBubbleSkipped);
        eventParent.AddHandler(MacRoutedEvents.PointerPressed, parentBubbleHandledToo, handledEventsToo: true);

        eventChild.RaiseEvent(new MacPointerRoutedEventArgs(
            new MacPointerEventArgs(new MacPoint(12f, 12f), MacPointerButton.Left),
            MacRoutedEvents.PreviewPointerPressed,
            eventChild));
        eventChild.RaiseEvent(new MacPointerRoutedEventArgs(
            new MacPointerEventArgs(new MacPoint(12f, 12f), MacPointerButton.Left),
            MacRoutedEvents.PointerPressed,
            eventChild));

        Ensure(
            routeTrace.Count == 4 &&
            string.Equals(routeTrace[0], "tunnel:parent", StringComparison.Ordinal) &&
            string.Equals(routeTrace[1], "tunnel:child", StringComparison.Ordinal) &&
            string.Equals(routeTrace[2], "bubble:child", StringComparison.Ordinal) &&
            string.Equals(routeTrace[3], "bubble:parent-handled-too", StringComparison.Ordinal),
            $"MacRoutedEvent Tunnel/Bubble trace mismatch: [{string.Join(", ", routeTrace)}].");

        Ensure(
            eventParent.RemoveHandler(MacRoutedEvents.PreviewPointerPressed, parentTunnel),
            "MacElement.RemoveHandler failed to detach Tunnel handler.");

        MacRoutedEvent<MacRoutedEventArgs> customEvent = MacRoutedEvents.Register<MacRoutedEventArgs>(
            "AotSmokeCustomBubble",
            MacRoutingStrategy.Bubble,
            typeof(Program));
        int customBubbleHits = 0;
        eventParent.AddHandler(customEvent, (_, _) => customBubbleHits++);
        eventChild.RaiseEvent(new MacRoutedEventArgs(customEvent, eventChild));
        Ensure(customBubbleHits == 1, $"Custom MacRoutedEvent bubble failed: hits={customBubbleHits}.");

        // 18b. MacElement.Opacity group SaveLayer compositing vs leaf zero-layer fast path.
        var opacityGroup = new MacStackPanel(MacOrientation.Horizontal, spacing: 6f)
        {
            Width = 200f,
            Height = 40f,
            Opacity = 0.5f
        }.AddRange(
            new MacLabel("Layer A"),
            new MacLabel("Layer B"));
        opacityGroup.Measure(new MacSize(200f, 40f));
        opacityGroup.Arrange(new MacRect(0f, 0f, 200f, 40f));

        var opacityCanvas = new RecordingCanvas();
        opacityGroup.Render(opacityCanvas);
        Ensure(
            opacityCanvas.CountCommands(nameof(RecordingCanvas.SaveLayer)) == 1 &&
            opacityCanvas.SaveDepth == 0,
            $"Composite MacElement.Opacity SaveLayer check failed: saveLayers={opacityCanvas.CountCommands(nameof(RecordingCanvas.SaveLayer))}, depth={opacityCanvas.SaveDepth}.");

        var leafOpacityLabel = new MacLabel("Leaf") { Width = 80f, Height = 24f, Opacity = 0.5f };
        leafOpacityLabel.Measure(new MacSize(80f, 24f));
        leafOpacityLabel.Arrange(new MacRect(0f, 0f, 80f, 24f));
        var leafCanvas = new RecordingCanvas();
        leafOpacityLabel.Render(leafCanvas);
        Ensure(
            leafCanvas.CountCommands(nameof(RecordingCanvas.SaveLayer)) == 0 &&
            leafCanvas.SaveDepth == 0,
            "Leaf MacElement.Opacity unexpectedly triggered SaveLayer.");

        // 18c. MacStyleSheet scoped class + type rules without reflection.
        var styleSheet = new MacStyleSheet()
            .Add(MacStyle.ForClass("aot-card").Set(static e => e.Padding = new MacThickness(12f)))
            .Add(MacStyle.ForType<MacLabel>("aot-title").Set<MacLabel>(static lbl => lbl.Opacity = 0.85f));
        var styledContainer = new MacStackPanel();
        styledContainer.AddClass("aot-card");
        var styledLabel = new MacLabel("Styled AOT Title");
        styledLabel.AddClass("aot-title");
        styledContainer.Add(styledLabel);
        styledContainer.StyleSheet = styleSheet;

        Ensure(
            styledContainer.HasClass("aot-card") &&
            styledContainer.Padding == new MacThickness(12f) &&
            Math.Abs(styledLabel.Opacity - 0.85f) < 0.001f,
            "MacStyleSheet failed to apply scoped class/type setters to subtree.");

        // 18d. MacTheme.CreateCustom / CreateFromHex OKLCH brand derivation + WCAG-AA contrast + custom tokens.
        MacTheme customTheme = MacTheme.CreateCustom(
            MacThemeMode.Dark,
            MacVisualStyle.LiquidGlass,
            MacColor.FromHex("#00C2A8"),
            fontFamily: "Inter",
            fontScale: 1.25f,
            overrides: new MacThemeOverrides
            {
                CornerRadiusScale = 1.5f,
                CustomTokens = new Dictionary<string, MacColor>
                {
                    ["brand.highlight"] = MacColor.FromHex("#FF9F0A")
                }
            });
        Ensure(
            customTheme.HasCustomAccent &&
            customTheme.HasOverrides &&
            Math.Abs(customTheme.FontScale - 1.25f) < 0.001f &&
            Math.Abs(customTheme.CornerRadiusScale - 1.5f) < 0.001f &&
            customTheme.TryGetToken("brand.highlight", out MacColor customToken) &&
            customToken == MacColor.FromHex("#FF9F0A") &&
            MacTheme.ComputeContrastRatio(customTheme.AccentForegroundColor, customTheme.AccentColor) >= 4.5,
            "MacTheme.CreateCustom OKLCH derivation, token lookup, or WCAG-AA contrast check failed.");

        MacTheme hexTheme = MacTheme.CreateFromHex(MacThemeMode.Light, MacVisualStyle.LiquidGlass, "#FF5A36");
        Ensure(
            hexTheme.HasCustomAccent &&
            hexTheme.AccentColor == MacColor.FromHex("#FF5A36") &&
            MacTheme.ComputeContrastRatio(hexTheme.AccentForegroundColor, hexTheme.AccentColor) >= 4.5,
            "MacTheme.CreateFromHex brand derivation or WCAG-AA contrast check failed.");

        // 18e. MacStoryboard deterministic sequential stepping with keyframes & built-in interpolators.
        float animatedFloat = 0f;
        var floatAnim = new MacPropertyAnimation<float>(0f, 100f, durationSeconds: 0.4, setter: v => animatedFloat = v)
            .AddKeyFrame(0.0, 0f)
            .AddKeyFrame(0.5, 60f, MacEasingType.Linear)
            .AddKeyFrame(1.0, 100f, MacEasingType.Linear);
        MacColor animatedColor = MacColor.Black;
        var colorAnim = new MacPropertyAnimation<MacColor>(
            MacColor.Black,
            MacColor.White,
            durationSeconds: 0.2,
            setter: c => animatedColor = c);

        bool storyboardCompleted = false;
        using (var storyboard = new MacStoryboard { Mode = MacStoryboardMode.Sequential }
            .Add(floatAnim)
            .Add(colorAnim))
        {
            storyboard.Completed += () => storyboardCompleted = true;
            storyboard.Begin();
            Ensure(storyboard.IsRunning && !storyboard.IsCompleted, "MacStoryboard.Begin did not enter running state.");

            Ensure(
                storyboard.Step(0.2, reduceMotionOverride: false) &&
                Math.Abs(animatedFloat - 60f) < 0.5f,
                $"MacStoryboard mid-keyframe step mismatch: value={animatedFloat}.");

            Ensure(
                storyboard.Step(0.2, reduceMotionOverride: false) &&
                Math.Abs(animatedFloat - 100f) < 0.01f &&
                !storyboard.IsCompleted,
                $"MacStoryboard sequential handoff check failed: value={animatedFloat}, completed={storyboard.IsCompleted}.");

            Ensure(
                !storyboard.Step(0.25, reduceMotionOverride: false) &&
                storyboard.IsCompleted &&
                storyboardCompleted &&
                animatedColor == MacColor.White,
                "MacStoryboard completion or color interpolation check failed.");
        }

        // 18f. MacCanvas absolute coordinates, Left+Right/Top+Bottom inset stretching, and ZIndex hit-testing.
        var absCanvas = new MacCanvas { Width = 300f, Height = 200f };
        var frontButton = new MacPushButton("Front") { Width = 100f, Height = 40f };
        var backButton = new MacPushButton("Back") { Width = 100f, Height = 40f };
        var stretchedBox = new MacPushButton("Stretch");
        absCanvas.Add(frontButton, left: 20f, top: 20f, zIndex: 10);
        absCanvas.Add(backButton, left: 20f, top: 20f, zIndex: 1);
        MacCanvas.SetLeft(stretchedBox, 10f);
        MacCanvas.SetRight(stretchedBox, 10f);
        MacCanvas.SetTop(stretchedBox, 120f);
        MacCanvas.SetBottom(stretchedBox, 20f);
        absCanvas.Add(stretchedBox);

        absCanvas.Measure(new MacSize(300f, 200f));
        absCanvas.Arrange(new MacRect(0f, 0f, 300f, 200f));
        Ensure(
            Math.Abs(frontButton.Bounds.X - 20f) < 0.01f &&
            Math.Abs(frontButton.Bounds.Y - 20f) < 0.01f &&
            Math.Abs(stretchedBox.Bounds.Width - 280f) < 0.01f &&
            Math.Abs(stretchedBox.Bounds.Height - 60f) < 0.01f &&
            ReferenceEquals(absCanvas.HitTest(new MacPoint(40f, 35f)), frontButton),
            "MacCanvas layout, stretching, or ZIndex hit-testing check failed.");

        // 18g. MacGridSplitter column track resizing via keyboard and pointer drag.
        var splitGrid = new MacGrid { Width = 400f, Height = 120f }
            .AddColumn(MacGridLength.Pixels(120f), minWidth: 60f)
            .AddColumn(MacGridLength.Pixels(6f))
            .AddColumn(MacGridLength.Star(1f), minWidth: 60f)
            .AddRow(MacGridLength.Star(1f));
        var splitter = new MacGridSplitter
        {
            ResizeDirection = MacGridResizeDirection.Columns,
            KeyboardIncrement = 15f
        };
        splitGrid
            .Add(new MacLabel("Left Pane"), row: 0, col: 0)
            .Add(splitter, row: 0, col: 1)
            .Add(new MacLabel("Right Pane"), row: 0, col: 2);

        splitGrid.Measure(new MacSize(400f, 120f));
        splitGrid.Arrange(new MacRect(0f, 0f, 400f, 120f));
        float initialLeftColWidth = splitGrid.GetActualColumnWidth(0);

        float totalSplitterDelta = 0f;
        splitter.DragDeltaApplied += d => totalSplitterDelta += d;
        splitter.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        splitGrid.Measure(new MacSize(400f, 120f));
        splitGrid.Arrange(new MacRect(0f, 0f, 400f, 120f));
        float resizedLeftColWidth = splitGrid.GetActualColumnWidth(0);
        Ensure(
            splitter.EffectiveResizeDirection == MacGridResizeDirection.Columns &&
            totalSplitterDelta > 10f &&
            resizedLeftColWidth > initialLeftColWidth + 10f,
            $"MacGridSplitter resize check failed: before={initialLeftColWidth}, after={resizedLeftColWidth}, delta={totalSplitterDelta}.");

        // 18h. MacUndoHistory execute/undo/redo, transactional composite grouping, and rollback cancellation.
        var undoHistory = new MacUndoHistory(maxDepth: 16);
        int undoCounter = 0;
        undoHistory.ExecuteAndPush("Increment +10", () => undoCounter += 10, () => undoCounter -= 10);
        Ensure(
            undoCounter == 10 &&
            undoHistory.CanUndo &&
            undoHistory.UndoCount == 1 &&
            string.Equals(undoHistory.NextUndoDescription, "Increment +10", StringComparison.Ordinal),
            "MacUndoHistory ExecuteAndPush check failed.");

        using (undoHistory.BeginTransaction("Batch +5"))
        {
            undoHistory.ExecuteAndPush("Step A", () => undoCounter += 2, () => undoCounter -= 2);
            undoHistory.ExecuteAndPush("Step B", () => undoCounter += 3, () => undoCounter -= 3);
        }
        Ensure(
            undoCounter == 15 &&
            undoHistory.UndoCount == 2 &&
            string.Equals(undoHistory.NextUndoDescription, "Batch +5", StringComparison.Ordinal),
            "MacUndoHistory transaction commit check failed.");

        Ensure(
            undoHistory.Undo() &&
            undoCounter == 10 &&
            undoHistory.CanRedo &&
            string.Equals(undoHistory.NextRedoDescription, "Batch +5", StringComparison.Ordinal),
            "MacUndoHistory Undo check failed.");

        Ensure(undoHistory.RedoCommand.CanExecute(null), "MacUndoHistory.RedoCommand.CanExecute expected true.");
        undoHistory.RedoCommand.Execute(null);
        Ensure(undoCounter == 15 && undoHistory.RedoCount == 0, "MacUndoHistory RedoCommand execution failed.");

        using (undoHistory.BeginTransaction("Rolled Back"))
        {
            undoHistory.ExecuteAndPush("Temporary +100", () => undoCounter += 100, () => undoCounter -= 100);
            undoHistory.CancelTransaction();
        }
        Ensure(
            undoCounter == 15 && undoHistory.UndoCount == 2,
            $"MacUndoHistory CancelTransaction rollback check failed: counter={undoCounter}, count={undoHistory.UndoCount}.");
    }

    private static MacDataGrid VerifySeries08EnterpriseDataGrid()
    {
        var entGrid = new MacDataGrid
        {
            Width = 520f,
            Height = 180f,
            ShowSummaryRow = true,
            AutomationId = "aot.datagrid"
        };

        var activeCol = new MacDataGridColumn("active", "Active", 68f)
        {
            FreezePosition = MacDataGridFreezePosition.Left,
            IsCheckBoxColumn = true,
            CheckStateSelector = static item => item is EnterpriseGridRow row && row.Active,
            CheckStateSetter = static (item, value) =>
            {
                if (item is EnterpriseGridRow row)
                    row.Active = value;
            },
            ValueSelector = static item => item is EnterpriseGridRow row ? (row.Active ? "Yes" : "No") : string.Empty
        };
        var serviceCol = new MacDataGridColumn("service", "Service", 120f)
        {
            WidthMode = MacDataGridColumnWidthMode.Star,
            StarWeight = 2f,
            ValueSelector = static item => item is EnterpriseGridRow row ? row.Service : string.Empty,
            SummarySelector = static items => $"{items.Count} services"
        };
        var regionCol = new MacDataGridColumn("region", "Region", 110f)
        {
            FreezePosition = MacDataGridFreezePosition.Right,
            ValueSelector = static item => item is EnterpriseGridRow row ? row.Region : string.Empty
        };

        // Add out of band order to prove VisibleColumns places Left frozen -> Center star -> Right frozen.
        entGrid.AddColumn(regionCol).AddColumn(serviceCol).AddColumn(activeCol);

        var row0 = new EnterpriseGridRow("Alpha", "US-East", active: true);
        var rows = new object[]
        {
            row0,
            new EnterpriseGridRow("Beta", "EU-West", active: false),
            new EnterpriseGridRow("Gamma", "US-East", active: true),
            new EnterpriseGridRow("Delta", "AP-South", active: false)
        };
        entGrid.SetItems(rows);

        entGrid.Measure(new MacSize(520f, 180f));
        entGrid.Arrange(new MacRect(0f, 0f, 520f, 180f));
        entGrid.Render(new RecordingCanvas());

        Ensure(
            entGrid.VisibleColumns.Count == 3 &&
            ReferenceEquals(entGrid.VisibleColumns[0], activeCol) &&
            ReferenceEquals(entGrid.VisibleColumns[1], serviceCol) &&
            ReferenceEquals(entGrid.VisibleColumns[2], regionCol),
            "MacDataGrid frozen column band ordering check failed.");

        Ensure(
            serviceCol.ActualWidth > 200f,
            $"MacDataGrid Star column width distribution failed: actual={serviceCol.ActualWidth}.");

        // Zero-reflection checkbox read/write delegates.
        Ensure(activeCol.CheckStateSelector is not null && activeCol.CheckStateSetter is not null, "Checkbox column delegates missing.");
        Ensure(activeCol.CheckStateSelector!(row0), "Expected initial checkbox state true for Alpha.");
        activeCol.CheckStateSetter!(row0, false);
        Ensure(!row0.Active && !activeCol.CheckStateSelector!(row0), "Checkbox setter did not toggle row state.");
        activeCol.CheckStateSetter!(row0, true);

        // Per-column filtering + TSV export of selected rows.
        entGrid.SetColumnFilter(regionCol, "US-East");
        Ensure(entGrid.ViewItems.Count == 2, $"MacDataGrid per-column filter expected 2 rows, actual {entGrid.ViewItems.Count}.");

        entGrid.Selection.SelectAll(entGrid.ViewItems.Count);
        string tsv = entGrid.CopySelectionAsTsv(includeHeaders: true);
        Ensure(
            tsv.Contains("Active\tService\tRegion", StringComparison.Ordinal) &&
            tsv.Contains("Alpha", StringComparison.Ordinal) &&
            tsv.Contains("Gamma", StringComparison.Ordinal) &&
            !tsv.Contains("Beta", StringComparison.Ordinal),
            $"MacDataGrid.CopySelectionAsTsv output mismatch: {tsv}");

        entGrid.ClearColumnFilters();
        entGrid.Selection.Clear();
        Ensure(entGrid.ViewItems.Count == 4, $"MacDataGrid.ClearColumnFilters expected 4 rows, actual {entGrid.ViewItems.Count}.");
        return entGrid;
    }

    private static MacTreeView VerifySeries08TreeView()
    {
        var rootNode = new MacTreeNode("root", "Workspace", MacIconGlyph.Folder);
        var srcNode = new MacTreeNode("src", "Source", MacIconGlyph.Folder);
        var leafNode = new MacTreeNode("file", "Program.cs", MacIconGlyph.File);
        rootNode.AddChild(srcNode);
        srcNode.AddChild(leafNode);
        var docsRoot = new MacTreeNode("docs", "Docs", MacIconGlyph.Folder);

        Ensure(
            leafNode.IsDescendantOf(rootNode) &&
            leafNode.IsDescendantOf(srcNode) &&
            !rootNode.IsDescendantOf(leafNode) &&
            !docsRoot.IsDescendantOf(rootNode),
            "MacTreeNode.IsDescendantOf hierarchy check failed.");

        var treeView = new MacTreeView
        {
            Width = 280f,
            Height = 160f,
            ShowCheckBoxes = true,
            AllowDragReorder = true
        };
        treeView.AddRoot(rootNode).AddRoot(docsRoot);
        treeView.ExpandAll();
        Ensure(treeView.VisibleRows.Count == 4, $"MacTreeView expected 4 expanded visible rows, actual {treeView.VisibleRows.Count}.");

        Ensure(
            !treeView.TryMoveNode(rootNode, leafNode, 0),
            "MacTreeView.TryMoveNode must reject cyclic reparenting into a descendant.");
        Ensure(
            treeView.TryMoveNode(leafNode, docsRoot, 0) &&
            leafNode.IsDescendantOf(docsRoot) &&
            !leafNode.IsDescendantOf(rootNode),
            "MacTreeView.TryMoveNode valid reparenting check failed.");

        return treeView;
    }

    private static MacCodeEditor VerifySeries08CodeEditor()
    {
        var codeEditor = new MacCodeEditor
        {
            Width = 420f,
            Height = 140f,
            Language = MacCodeLanguage.CSharp,
            Text = "var alpha = 1;\nvar beta = alpha + alpha;\n"
        };

        codeEditor.OpenReplace("alpha");
        Ensure(
            codeEditor.IsFindBarOpen &&
            codeEditor.IsReplaceMode &&
            codeEditor.FindMatchCount == 3,
            $"MacCodeEditor.OpenReplace match count mismatch: count={codeEditor.FindMatchCount}.");

        Ensure(
            codeEditor.FindNext() && codeEditor.ActiveFindMatchIndex == 1,
            $"MacCodeEditor.FindNext mismatch: activeIndex={codeEditor.ActiveFindMatchIndex}.");

        codeEditor.ReplaceQuery = "omega";
        Ensure(
            codeEditor.ReplaceCurrent() && codeEditor.FindMatchCount == 2,
            $"MacCodeEditor.ReplaceCurrent mismatch: remaining={codeEditor.FindMatchCount}.");

        int replacedRemaining = codeEditor.ReplaceAll();
        Ensure(
            replacedRemaining == 2 &&
            !codeEditor.Text.Contains("alpha", StringComparison.Ordinal) &&
            codeEditor.Text.Contains("omega", StringComparison.Ordinal),
            $"MacCodeEditor.ReplaceAll mismatch: replaced={replacedRemaining}, text={codeEditor.Text}");

        Ensure(
            codeEditor.Undo() &&
            codeEditor.Undo() &&
            codeEditor.Text.Contains("var alpha = 1;", StringComparison.Ordinal),
            "MacCodeEditor Find/Replace undo restoration failed.");

        codeEditor.CloseFindReplace();
        Ensure(!codeEditor.IsFindBarOpen, "MacCodeEditor.CloseFindReplace did not close Find/Replace bar.");
        return codeEditor;
    }

    private static void VerifySeries08SingleLineEditCore()
    {
        const string familyEmoji = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466";
        var editCore = new MacSingleLineEditCore(undoCapacity: 32);

        Ensure(
            editCore.InsertText("渲染" + familyEmoji + "API\r\n") &&
            string.Equals(editCore.Text, "渲染" + familyEmoji + "API", StringComparison.Ordinal),
            "MacSingleLineEditCore single-line insertion & newline sanitization failed.");

        // Caret right after the ZWJ family emoji cluster; single Backspace must delete whole cluster atomically.
        editCore.CaretIndex = 2 + familyEmoji.Length;
        Ensure(
            editCore.HandleKeyDown(new MacKeyEventArgs(MacKey.Backspace)) &&
            string.Equals(editCore.Text, "渲染API", StringComparison.Ordinal),
            $"MacSingleLineEditCore grapheme-atomic backspace failed: text=\"{editCore.Text}\".");

        Ensure(
            editCore.Undo() &&
            string.Equals(editCore.Text, "渲染" + familyEmoji + "API", StringComparison.Ordinal) &&
            editCore.Redo() &&
            string.Equals(editCore.Text, "渲染API", StringComparison.Ordinal),
            "MacSingleLineEditCore Undo/Redo check failed.");

        editCore.HandleImeComposition(new MacImeCompositionEventArgs(
            "zhong",
            cursorIndex: 5,
            isActive: true,
            isCommitted: false));
        string displayWithIme = editCore.GetDisplayTextWithPreedit(out int preeditStart, out int preeditLength);
        Ensure(
            editCore.IsComposingIme &&
            preeditStart == 2 &&
            preeditLength == 5 &&
            displayWithIme.Contains("zhong", StringComparison.Ordinal),
            $"MacSingleLineEditCore IME preedit projection failed: start={preeditStart}, len={preeditLength}, text=\"{displayWithIme}\".");

        editCore.ClearImeComposition();
        Ensure(!editCore.IsComposingIme, "MacSingleLineEditCore.ClearImeComposition failed.");
    }

    private static void VerifySeries08TooltipService()
    {
        var tipTarget = new MacPushButton("Export Snapshot")
        {
            Width = 140f,
            Height = 32f,
            Tooltip = "导出渲染API快照",
            TooltipShortcut = "Ctrl+E",
            TooltipPlacement = MacTooltipPlacement.Top
        };
        tipTarget.Measure(new MacSize(140f, 32f));
        tipTarget.Arrange(new MacRect(40f, 80f, 140f, 32f));

        var tooltipService = new MacTooltipService
        {
            ShowDelaySeconds = 0.2,
            HideDelaySeconds = 0.05
        };
        tooltipService.OnPointerMoved(tipTarget, new MacPoint(100f, 96f));
        Ensure(
            !tooltipService.IsTooltipVisible && tooltipService.HasActiveAnimation,
            "MacTooltipService should be pending hover delay before stepping.");

        tooltipService.Step(0.25);
        tooltipService.Step(0.15);
        Ensure(
            tooltipService.IsTooltipVisible &&
            string.Equals(tooltipService.ActiveText, "导出渲染API快照", StringComparison.Ordinal) &&
            string.Equals(tooltipService.ActiveShortcut, "Ctrl+E", StringComparison.Ordinal),
            "MacTooltipService failed to activate tooltip after hover delay.");

        var tipCanvas = new RecordingCanvas();
        tooltipService.Render(tipCanvas, new MacRect(0f, 0f, 640f, 400f), MacTheme.Light(MacVisualStyle.LiquidGlass));
        Ensure(
            tipCanvas.Records.Count > 0 && !tooltipService.TooltipBounds.IsEmpty,
            "MacTooltipService.Render did not draw tooltip bounds.");

        tooltipService.Hide();
        Ensure(!tooltipService.IsTooltipVisible, "MacTooltipService.Hide did not dismiss active tooltip.");
    }

    private static MacWebView VerifySeries08WebView()
    {
        var webView = new MacWebView
        {
            Width = 420f,
            Height = 160f,
            ShowAddressChrome = true
        };

        bool navCompleted = false;
        webView.NavigationCompleted += e =>
        {
            if (e.IsSuccess)
                navCompleted = true;
        };

        bool navigated = webView.NavigateToString(
            "<html><head><title>MacUI NativeAOT Web</title></head><body><h1>渲染API Ready</h1></body></html>",
            new Uri("https://macui.local/aot"));
        Ensure(
            navigated &&
            navCompleted &&
            webView.NavigationState == MacWebViewNavigationState.Completed &&
            string.Equals(webView.DocumentTitle, "MacUI NativeAOT Web", StringComparison.Ordinal),
            "MacWebView.NavigateToString headless completion or title extraction failed.");

        string? titleJson = webView.ExecuteScriptAsync("document.title").GetAwaiter().GetResult();
        string? sumJson = webView.ExecuteScriptAsync("21 + 21").GetAwaiter().GetResult();
        Ensure(
            string.Equals(titleJson, "\"MacUI NativeAOT Web\"", StringComparison.Ordinal) &&
            string.Equals(sumJson, "42", StringComparison.Ordinal),
            $"MacWebView.ExecuteScriptAsync mismatch: title={titleJson}, sum={sumJson}.");

        return webView;
    }

    private static MacDateTimePicker VerifySeries08DateTimePicker()
    {
        var minDate = new DateTime(2026, 1, 1, 0, 0, 0);
        var maxDate = new DateTime(2026, 12, 31, 23, 59, 59);
        var initialDate = new DateTime(2026, 12, 15, 14, 30, 45);

        var picker = new MacDateTimePicker(initialDate)
        {
            MinDateTime = minDate,
            MaxDateTime = maxDate,
            ShowSeconds = true,
            Use24HourFormat = true,
            Width = 240f
        };
        Ensure(
            string.Equals(picker.DisplayText, "2026-12-15 14:30:45", StringComparison.Ordinal),
            $"MacDateTimePicker.DisplayText mismatch: \"{picker.DisplayText}\".");

        picker.SelectedDateTime = new DateTime(2028, 6, 1, 12, 0, 0);
        Ensure(picker.SelectedDateTime == maxDate, "MacDateTimePicker did not clamp value above MaxDateTime.");
        picker.SelectedDateTime = initialDate;
        return picker;
    }

    private static MacTabStrip VerifySeries08TabStrip()
    {
        var tabStrip = new MacTabStrip
        {
            Width = 480f,
            Height = 36f,
            AutomationId = "aot.tabstrip"
        };
        tabStrip.AddTab("Overview", MacIconGlyph.Home, isClosable: false, isPinned: true);
        tabStrip.AddTab("Inspector", MacIconGlyph.Settings);
        tabStrip.AddTab("Diagnostics", MacIconGlyph.Terminal);

        tabStrip.Measure(new MacSize(480f, 36f));
        tabStrip.Arrange(new MacRect(0f, 0f, 480f, 36f));
        Ensure(
            tabStrip.Items.Count == 3 &&
            tabStrip.MoveTab(2, 1) &&
            string.Equals(tabStrip.Items[1].Title, "Diagnostics", StringComparison.Ordinal),
            "MacTabStrip setup or tab reorder failed.");

        tabStrip.SelectedIndex = 0;
        return tabStrip;
    }

    private static MacCollectionView VerifySeries08CollectionView()
    {
        var items = new object[] { "LiquidGlass", "Squircle", "HarfBuzz", "Wayland", "Win32", "NativeAOT" };
        var collectionView = new MacCollectionView
        {
            Width = 360f,
            Height = 160f,
            ItemWidth = 100f,
            ItemHeight = 64f,
            SelectionMode = MacSelectionMode.Multiple
        };
        collectionView.SetItems(items);
        collectionView.SelectedIndex = 2;

        collectionView.Measure(new MacSize(360f, 160f));
        collectionView.Arrange(new MacRect(0f, 0f, 360f, 160f));
        collectionView.Render(new RecordingCanvas());

        Ensure(
            collectionView.ItemCount == 6 &&
            collectionView.ColumnsCount >= 2 &&
            collectionView.LastRenderedItemCount > 0 &&
            collectionView.IsIndexSelected(2) &&
            !collectionView.GetItemBounds(0).IsEmpty,
            $"MacCollectionView virtualization/selection check failed: cols={collectionView.ColumnsCount}, rendered={collectionView.LastRenderedItemCount}.");

        return collectionView;
    }

    private static (MacChart Gauge, MacChart Sparkline, MacChart DualY) VerifySeries08Charts()
    {
        var gaugeChart = new MacChart("CPU Load", "Realtime", MacChartType.Gauge)
        {
            Width = 220f,
            Height = 180f,
            GaugeMin = 0d,
            GaugeMax = 100d,
            GaugeValue = 72.5d,
            GaugeTarget = 80d,
            GaugeUnit = "%"
        };
        gaugeChart.Measure(new MacSize(220f, 180f));
        gaugeChart.Arrange(new MacRect(0f, 0f, 220f, 180f));
        var gaugeCanvas = new RecordingCanvas();
        gaugeChart.Render(gaugeCanvas);
        Ensure(gaugeCanvas.Records.Count > 0, "MacChart (Gauge) rendered no draw records.");

        var sparkChart = new MacChart(chartType: MacChartType.Sparkline)
        {
            Width = 140f,
            Height = 36f
        };
        sparkChart.AddSeries("FPS", new[]
        {
            new MacChartPoint("1", 120d),
            new MacChartPoint("2", 138d),
            new MacChartPoint("3", 144d),
            new MacChartPoint("4", 142d)
        });
        sparkChart.Measure(new MacSize(140f, 36f));
        sparkChart.Arrange(new MacRect(0f, 0f, 140f, 36f));
        var sparkCanvas = new RecordingCanvas();
        sparkChart.Render(sparkCanvas);
        Ensure(sparkCanvas.Records.Count > 0, "MacChart (Sparkline) rendered no draw records.");

        var dualYChart = new MacChart("Throughput vs Latency", "Dual-Y", MacChartType.Line)
        {
            Width = 360f,
            Height = 180f,
            ShowSecondaryYAxis = true,
            SecondaryYAxisTitle = "ms"
        };
        dualYChart.AddSeries(new MacChartSeries(
            "Req/s",
            new[]
            {
                new MacChartPoint("Q1", 1200d),
                new MacChartPoint("Q2", 1850d),
                new MacChartPoint("Q3", 2400d)
            })
        {
            AxisSide = MacChartAxisSide.Primary
        });
        dualYChart.AddSeries(new MacChartSeries(
            "P99 ms",
            new[]
            {
                new MacChartPoint("Q1", 14.2d),
                new MacChartPoint("Q2", 11.8d),
                new MacChartPoint("Q3", 9.5d)
            })
        {
            AxisSide = MacChartAxisSide.Secondary
        });
        dualYChart.Measure(new MacSize(360f, 180f));
        dualYChart.Arrange(new MacRect(0f, 0f, 360f, 180f));
        var dualYCanvas = new RecordingCanvas();
        dualYChart.Render(dualYCanvas);
        Ensure(
            dualYChart.ShowSecondaryYAxis &&
            dualYChart.Series.Count == 2 &&
            dualYCanvas.Records.Count > 0,
            "MacChart (Dual-Y) render or series setup check failed.");

        return (gaugeChart, sparkChart, dualYChart);
    }

    private static MacDockWorkspace VerifySeries08DockWorkspace()
    {
        var dock = new MacDockWorkspace
        {
            Width = 560f,
            Height = 260f,
            LeftWidth = 170f,
            RightWidth = 180f,
            BottomHeight = 100f
        };
        dock.AddPane(new MacDockPane
        {
            Id = "explorer",
            Title = "Explorer",
            Zone = MacDockZone.Left,
            Content = new MacLabel("Project Tree")
        });
        dock.AddPane(new MacDockPane
        {
            Id = "editor",
            Title = "Editor",
            Zone = MacDockZone.Center,
            Content = new MacLabel("Code Surface")
        });
        dock.AddPane(new MacDockPane
        {
            Id = "output",
            Title = "Output",
            Zone = MacDockZone.Bottom,
            Content = new MacLabel("Build Log")
        });

        string savedJson = dock.SaveLayoutJson();
        Ensure(
            !string.IsNullOrWhiteSpace(savedJson) &&
            savedJson.Contains("\"explorer\"", StringComparison.Ordinal) &&
            savedJson.Contains("\"output\"", StringComparison.Ordinal),
            "MacDockWorkspace.SaveLayoutJson produced invalid JSON.");

        dock.LeftWidth = 240f;
        dock.DockPane("output", MacDockZone.Right);
        dock.SetZoneVisibility(MacDockZone.Left, false);

        Ensure(dock.RestoreLayoutJson(savedJson), "MacDockWorkspace.RestoreLayoutJson returned false.");
        Ensure(
            Math.Abs(dock.LeftWidth - 170f) < 0.5f &&
            dock.IsZoneVisible(MacDockZone.Left) &&
            dock.BottomPanes.Count == 1 &&
            string.Equals(dock.BottomPanes[0].Id, "output", StringComparison.Ordinal),
            "MacDockWorkspace.RestoreLayoutJson did not restore split sizes, visibility, and pane zones.");

        return dock;
    }

    private static MacPropertyGrid VerifySeries08PropertyGrid()
    {
        var target = new SmokeInspectTarget();
        var propGrid = new MacPropertyGrid
        {
            Width = 360f,
            Height = 200f
        };

        // Strictly zero-reflection BindTarget<T> under NativeAOT.
        propGrid.BindTarget(target, new MacPropertyDescriptor<SmokeInspectTarget>[]
        {
            new(
                key: "title",
                name: "Title",
                category: "Appearance",
                kind: MacPropertyKind.Text,
                getter: static t => t.Title,
                setter: static (t, v) => t.Title = v?.ToString() ?? string.Empty),
            new(
                key: "blur",
                name: "Blur Radius",
                category: "Appearance",
                kind: MacPropertyKind.Slider,
                getter: static t => t.BlurRadius,
                setter: static (t, v) => t.BlurRadius = v is double d ? d : (v is float f ? f : (v is int iv ? iv : 0.0)),
                min: 0.0,
                max: 64.0,
                step: 2.0),
            new(
                key: "squircle",
                name: "Squircle",
                category: "Geometry",
                kind: MacPropertyKind.Toggle,
                getter: static t => t.UseSquircle,
                setter: static (t, v) => t.UseSquircle = v is bool b && b),
            new(
                key: "quality",
                name: "Quality",
                category: "Rendering",
                kind: MacPropertyKind.Choice,
                getter: static t => t.Quality,
                setter: static (t, v) => t.Quality = v?.ToString() ?? "High",
                options: new[] { "Low", "Medium", "High" })
        });

        Ensure(propGrid.Items.Count == 4, $"MacPropertyGrid.BindTarget expected 4 items, actual {propGrid.Items.Count}.");
        Ensure(
            propGrid.SetPropertyValue("title", "Liquid Glass") &&
            string.Equals(target.Title, "Liquid Glass", StringComparison.Ordinal) &&
            propGrid.SetPropertyValue("squircle", false) &&
            !target.UseSquircle &&
            propGrid.SetPropertyValue("blur", 40.0) &&
            Math.Abs(target.BlurRadius - 40.0) < 0.01,
            "MacPropertyGrid.BindTarget<T> live write-back check failed.");

        return propGrid;
    }

    private static MacMarkdownView VerifySeries08MarkdownView()
    {
        const string sampleMarkdown =
            "# Series 0.8\n\n" +
            "NativeAOT **Markdown** 渲染API.\n\n" +
            "```csharp\n" +
            "public sealed class Demo { int x = 42; }\n" +
            "```\n";

        var markdownView = new MacMarkdownView(sampleMarkdown)
        {
            Width = 380f,
            Height = 200f,
            AllowSelection = true
        };
        markdownView.Measure(new MacSize(380f, 200f));
        markdownView.Arrange(new MacRect(0f, 0f, 380f, 200f));
        var mdCanvas = new RecordingCanvas();
        markdownView.Render(mdCanvas);

        Ensure(
            markdownView.CodeBlockCount == 1 &&
            MacMarkdownView.ResolveCodeLanguage("csharp") == MacCodeLanguage.CSharp &&
            mdCanvas.Records.Count > 0,
            "MacMarkdownView fenced code block parsing or rendering check failed.");

        IReadOnlyList<MacCodeToken> syntaxTokens = MacCodeSyntaxTokenizer.TokenizeLine(
            "public sealed class Demo { int x = 42; }",
            MacCodeLanguage.CSharp);
        bool hasKeywordToken = false;
        bool hasNumberToken = false;
        for (int i = 0; i < syntaxTokens.Count; i++)
        {
            if (syntaxTokens[i].Kind == MacCodeTokenKind.Keyword)
                hasKeywordToken = true;
            else if (syntaxTokens[i].Kind == MacCodeTokenKind.Number)
                hasNumberToken = true;
        }
        Ensure(
            hasKeywordToken && hasNumberToken,
            "MacCodeSyntaxTokenizer did not produce Keyword and Number syntax highlighting tokens.");

        markdownView.Select(0, 10);
        Ensure(
            markdownView.HasSelection &&
            markdownView.SelectionLength == 10 &&
            markdownView.SelectedText.Length == 10,
            "MacMarkdownView range selection failed.");

        markdownView.SelectAll();
        string copiedMarkdown = markdownView.CopySelection();
        Ensure(
            copiedMarkdown.Contains("Series 0.8", StringComparison.Ordinal) &&
            copiedMarkdown.Contains("Demo", StringComparison.Ordinal),
            "MacMarkdownView.CopySelection did not export expected document text.");

        markdownView.ClearSelection();
        Ensure(!markdownView.HasSelection, "MacMarkdownView.ClearSelection failed.");
        return markdownView;
    }

    private static (int A11yNodes, int VirtualChildNodes, int UiaFragments, int AtSpiNodes, int PatternChecks) VerifySeries08Accessibility(
        MacDataGrid entGrid,
        MacTreeView treeView,
        MacCodeEditor codeEditor,
        MacWebView webView,
        MacDateTimePicker dateTimePicker,
        MacTabStrip tabStrip,
        MacCollectionView collectionView,
        MacChart gaugeChart,
        MacChart sparkChart,
        MacChart dualYChart,
        MacDockWorkspace dockWorkspace,
        MacPropertyGrid propertyGrid,
        MacMarkdownView markdownView)
    {
        var expander = new MacExpander(
            "Advanced Accessibility",
            new MacLabel("Live screen-reader section"),
            isExpanded: false);
        var a11yTextField = new MacTextField("Enter accessible text")
        {
            Width = 300f,
            Text = "Accessibility Ready",
            AutomationId = "aot.textfield",
            AccessibilityLiveRegion = "polite"
        };
        a11yTextField.Selection = new MacTextSelection(0, 13);

        // Verify direct semantic non-Custom roles across all Series 0.8 controls.
        MacElement[] semanticControls =
        {
            entGrid,
            treeView,
            codeEditor,
            webView,
            dateTimePicker,
            tabStrip,
            collectionView,
            gaugeChart,
            sparkChart,
            dualYChart,
            dockWorkspace,
            propertyGrid,
            markdownView,
            expander,
            a11yTextField
        };
        for (int i = 0; i < semanticControls.Length; i++)
        {
            Ensure(
                semanticControls[i].GetAccessibilityRole() != MacAccessibilityRole.Custom,
                $"Control {semanticControls[i].GetType().Name} reported MacAccessibilityRole.Custom.");
        }

        var a11yStack = new MacStackPanel(MacOrientation.Vertical, spacing: 8f)
        {
            Padding = new MacThickness(12f)
        }.AddRange(
            tabStrip,
            a11yTextField,
            expander,
            dateTimePicker,
            entGrid,
            treeView,
            codeEditor,
            collectionView,
            gaugeChart,
            sparkChart,
            dualYChart,
            dockWorkspace,
            propertyGrid,
            markdownView,
            webView);

        var a11yScroll = new MacScrollViewer
        {
            Content = a11yStack,
            SmoothScrolling = false
        };

        MacWindowRoot a11yRoot = MacDesktopApp.Create()
            .UseTitle("A11y Smoke")
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseContent(a11yScroll)
            .BuildRoot(registerGlobalContext: false);

        a11yRoot.RenderToCanvas(new RecordingCanvas(), new MacSize(800f, 520f));
        Ensure(
            a11yScroll.MaxScrollOffsetY > 50f,
            $"Expected scrollable Series 0.8 A11y viewport, actual MaxScrollOffsetY={a11yScroll.MaxScrollOffsetY}.");

        var a11yBuilder = new MacAccessibilityTreeBuilder(a11yRoot);
        IMacAccessibilityPatternProvider patternProvider = a11yBuilder;
        int raisedEventCount = 0;
        patternProvider.AccessibilityEventRaised += _ => raisedEventCount++;

        MacAccessibilityNode tree = a11yBuilder.BuildAccessibilityTree();
        int totalNodes = CountAccessibilityNodesAndAssertNoCustom(tree);
        Ensure(totalNodes >= 25, $"Expected >= 25 accessibility nodes in Series 0.8 tree, actual {totalNodes}.");

        int gridRuntimeId = MacAccessibilityTreeBuilder.GetRuntimeId(entGrid);
        int tabStripRuntimeId = MacAccessibilityTreeBuilder.GetRuntimeId(tabStrip);
        MacAccessibilityNode? gridNode = FindAccessibilityNodeByRuntimeId(tree, gridRuntimeId);
        MacAccessibilityNode? tabStripNode = FindAccessibilityNodeByRuntimeId(tree, tabStripRuntimeId);
        Ensure(
            gridNode is not null &&
            gridNode.Role == MacAccessibilityRole.DataGrid &&
            string.Equals(gridNode.AutomationId, "aot.datagrid", StringComparison.Ordinal) &&
            gridNode.RowCount == 4 &&
            gridNode.ColumnCount == 3,
            "MacDataGrid accessibility node metadata mismatch.");
        Ensure(
            tabStripNode is not null &&
            tabStripNode.Role == MacAccessibilityRole.Tab &&
            string.Equals(tabStripNode.AutomationId, "aot.tabstrip", StringComparison.Ordinal),
            "MacTabStrip accessibility node metadata mismatch.");

        // Verify virtual child nodes on MacDataGrid (Header + HeaderItems + DataItems) and MacTabStrip (TabItems).
        MacAccessibilityNode? headerNode = null;
        int dataItemCount = 0;
        int secondDataRowRuntimeId = 0;
        for (int i = 0; i < gridNode!.Children.Count; i++)
        {
            MacAccessibilityNode child = gridNode.Children[i];
            if (child.Role == MacAccessibilityRole.Header)
            {
                headerNode = child;
            }
            else if (child.Role == MacAccessibilityRole.DataItem)
            {
                if (child.RowIndex == 1)
                    secondDataRowRuntimeId = child.RuntimeId;
                dataItemCount++;
            }
        }
        Ensure(
            headerNode is not null &&
            headerNode.Children.Count == 3 &&
            headerNode.Children[0].Role == MacAccessibilityRole.HeaderItem &&
            dataItemCount == 4 &&
            secondDataRowRuntimeId > 0,
            $"MacDataGrid virtual child node check failed: hasHeader={headerNode is not null}, dataItems={dataItemCount}.");

        int tabItemCount = 0;
        int thirdTabRuntimeId = 0;
        for (int i = 0; i < tabStripNode!.Children.Count; i++)
        {
            MacAccessibilityNode child = tabStripNode.Children[i];
            if (child.Role == MacAccessibilityRole.TabItem)
            {
                if (tabItemCount == 2)
                    thirdTabRuntimeId = child.RuntimeId;
                tabItemCount++;
            }
        }
        Ensure(
            tabItemCount == 3 && thirdTabRuntimeId > 0,
            $"MacTabStrip virtual TabItem child check failed: count={tabItemCount}.");

        int virtualChildNodes = headerNode!.Children.Count + dataItemCount + tabItemCount;

        // Exercise IMacAccessibilityPatternProvider actions: Selection, ExpandCollapse, Scroll, GridCell, TextRange.
        int patternChecks = 0;
        Ensure(
            patternProvider.TrySelectItem(thirdTabRuntimeId) && tabStrip.SelectedIndex == 2,
            "IMacAccessibilityPatternProvider.TrySelectItem failed for virtual MacTabStrip TabItem.");
        patternChecks++;

        Ensure(
            patternProvider.TrySelectItem(secondDataRowRuntimeId) && entGrid.Selection.IsSelected(1),
            "IMacAccessibilityPatternProvider.TrySelectItem failed for virtual MacDataGrid DataItem.");
        patternChecks++;

        int expanderRuntimeId = MacAccessibilityTreeBuilder.GetRuntimeId(expander);
        Ensure(
            patternProvider.TryExpandCollapse(expanderRuntimeId, true) &&
            expander.IsExpanded &&
            patternProvider.TryExpandCollapse(expanderRuntimeId, false) &&
            !expander.IsExpanded,
            "IMacAccessibilityPatternProvider.TryExpandCollapse failed for MacExpander.");
        patternChecks++;

        int scrollRuntimeId = MacAccessibilityTreeBuilder.GetRuntimeId(a11yScroll);
        Ensure(
            patternProvider.TryScroll(scrollRuntimeId, horizontalPercent: null, verticalPercent: 50.0) &&
            a11yScroll.ScrollOffsetY > 0f,
            "IMacAccessibilityPatternProvider.TryScroll failed for MacScrollViewer.");
        patternChecks++;

        MacAccessibilityNode? gridCell = patternProvider.TryGetGridCell(gridRuntimeId, row: 0, column: 1);
        Ensure(
            gridCell is not null &&
            gridCell.Role == MacAccessibilityRole.DataItem &&
            gridCell.RowIndex == 0 &&
            gridCell.ColumnIndex == 1 &&
            string.Equals(gridCell.Value, "Alpha", StringComparison.Ordinal),
            $"IMacAccessibilityPatternProvider.TryGetGridCell mismatch: value=\"{gridCell?.Value}\".");
        patternChecks++;

        int textFieldRuntimeId = MacAccessibilityTreeBuilder.GetRuntimeId(a11yTextField);
        Ensure(
            patternProvider.TryGetTextRange(textFieldRuntimeId, out string rangeText, out int selStart, out int selLength) &&
            string.Equals(rangeText, "Accessibility Ready", StringComparison.Ordinal) &&
            selStart == 0 &&
            selLength == 13,
            $"IMacAccessibilityPatternProvider.TryGetTextRange mismatch: text=\"{rangeText}\", start={selStart}, len={selLength}.");
        patternChecks++;

        Ensure(
            raisedEventCount >= 4,
            $"Expected >= 4 IMacAccessibilityPatternProvider live events, actual {raisedEventCount}.");

        // Win32 UI Automation offline snapshot projection (IntPtr.Zero avoids live HWND/COM dependency).
        var win32Uia = new Win32AccessibilityProvider(IntPtr.Zero, a11yBuilder, dpiScale: 1f);
        Ensure(
            win32Uia.GetPropertyValue(Win32AccessibilityProvider.UiaControlTypePropertyId) is int rootUiaType &&
            rootUiaType == Win32AccessibilityProvider.UiaWindowControlTypeId &&
            win32Uia.GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId) is string rootUiaName &&
            rootUiaName.Contains("A11y Smoke", StringComparison.Ordinal) &&
            Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.DataGrid) == Win32AccessibilityProvider.UiaDataGridControlTypeId &&
            Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.DataItem) == Win32AccessibilityProvider.UiaDataItemControlTypeId &&
            Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Document) == Win32AccessibilityProvider.UiaDocumentControlTypeId &&
            Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Tab) == Win32AccessibilityProvider.UiaTabControlTypeId &&
            Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Tree) == Win32AccessibilityProvider.UiaTreeControlTypeId &&
            Win32AccessibilityProvider.MapLiveRegionPoliteness("polite") == UiaLiveSetting.Polite,
            "Win32AccessibilityProvider root property, live-region, or Series 0.8 role mapping check failed.");

        (int uiaFragments, bool sawGridPattern, bool sawTextPattern) = InspectUiaFragments(win32Uia, maxCount: 256);
        Ensure(
            uiaFragments >= 15 && sawGridPattern && sawTextPattern,
            $"Win32 UIA offline projection check failed: fragments={uiaFragments}, gridPattern={sawGridPattern}, textPattern={sawTextPattern}.");
        win32Uia.Disconnect();
        Ensure(win32Uia.IsDisconnected, "Win32AccessibilityProvider.Disconnect did not mark provider disconnected.");

        // Linux AT-SPI2 offline snapshot projection, table cell delegation, summary export & signal recording.
        int postActionNodes = CountAccessibilityNodesAndAssertNoCustom(a11yBuilder.BuildAccessibilityTree());
        int atspiNodes;
        using (var linuxBridge = new LinuxAccessibilityBridge { Provider = a11yBuilder })
        {
            AtSpiAccessibleNode? atSpiRoot = linuxBridge.BuildSnapshot();
            Ensure(
                atSpiRoot is not null &&
                string.Equals(atSpiRoot.AtSpiRole, "frame", StringComparison.Ordinal) &&
                atSpiRoot.Children.Count > 0,
                "LinuxAccessibilityBridge.BuildSnapshot failed.");

            atspiNodes = CountAtSpiNodes(atSpiRoot!);
            Ensure(
                atspiNodes == postActionNodes,
                $"AT-SPI2 projected node count ({atspiNodes}) differed from MacAccessibilityNode count ({postActionNodes}).");

            Ensure(
                string.Equals(LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.DataGrid), "table", StringComparison.Ordinal) &&
                string.Equals(LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Chart), "chart", StringComparison.Ordinal) &&
                string.Equals(LinuxAccessibilityBridge.MapRole(MacAccessibilityRole.Document), "document frame", StringComparison.Ordinal),
                "LinuxAccessibilityBridge.MapRole Series 0.8 role mapping mismatch.");

            AtSpiAccessibleNode? atSpiCell = linuxBridge.GetTableCell(gridRuntimeId, row: 0, column: 1);
            Ensure(
                atSpiCell is not null &&
                string.Equals(atSpiCell.AtSpiRole, "table cell", StringComparison.Ordinal) &&
                string.Equals(atSpiCell.Value, "Alpha", StringComparison.Ordinal),
                "LinuxAccessibilityBridge.GetTableCell offline delegation mismatch.");

            string atSpiSummary = linuxBridge.ExportSummary();
            Ensure(
                atSpiSummary.Contains("[table]", StringComparison.Ordinal) &&
                atSpiSummary.Contains("[page-tab]", StringComparison.Ordinal) &&
                atSpiSummary.Contains("[chart]", StringComparison.Ordinal),
                "LinuxAccessibilityBridge.ExportSummary missing expected Series 0.8 AT-SPI2 roles.");

            AtSpiSignalRecord focusSignal = linuxBridge.EmitFocusEvent(textFieldRuntimeId, isFocused: true, nodeName: "A11y Input");
            Ensure(
                string.Equals(focusSignal.MemberName, "StateChanged", StringComparison.Ordinal) &&
                string.Equals(focusSignal.Detail, "focused", StringComparison.Ordinal) &&
                linuxBridge.RecentEmittedSignals.Count > 0,
                "LinuxAccessibilityBridge offline signal recording check failed.");
        }

        return (totalNodes, virtualChildNodes, uiaFragments, atspiNodes, patternChecks);
    }

    private static int VerifySeries09HeadlessAndDevTools()
    {
        // 22. Series 0.9 RC1 — MacUI.Sharp.Headless (MacTestSession, MacVisualTreeQuery, MacSnapshotAssert)
        //     and built-in F12 DevTools (MacDevToolsOverlay & zero-reflection MacDevToolsInspector).
        MacHeadlessExtensions.EnsureSkiaRegistered();

        var titleLabel = new MacLabel("MacUI.Sharp V0.9 Headless & DevTools", MacTypographyRole.Title3)
        {
            Name = "aot_s09_title"
        };
        var inputField = new MacTextField("输入或测试文本 / Enter test text")
        {
            Name = "aot_s09_input",
            AutomationId = "aot.s09.input",
            Width = 260f
        };
        int actionClicks = 0;
        var actionButton = new MacPushButton("执行动作 / Run", MacButtonVariant.Primary)
        {
            Name = "aot_s09_button",
            AutomationId = "aot.s09.button",
            Width = 160f
        };
        actionButton.Clicked += () => actionClicks++;

        var content = new MacStackPanel(MacOrientation.Vertical, spacing: 10f)
        {
            Name = "aot_s09_panel",
            Padding = new MacThickness(16f)
        }.AddRange(titleLabel, inputField, actionButton);

        using var session = MacTestSession.Create(
            content,
            width: 720f,
            height: 440f,
            dpiScale: 1f,
            theme: MacTheme.Light(MacVisualStyle.LiquidGlass));

        MacDevToolsOverlay devTools = session.Root.EnableDevTools(MacKey.F12);
        Ensure(
            ReferenceEquals(session.Root.DevToolsOverlay, devTools) && !devTools.IsOpen,
            "MacWindowRoot.EnableDevTools did not attach a closed MacDevToolsOverlay.");

        // Headless visual tree query DSL (zero reflection).
        MacTextField? foundInput = session.FindByName<MacTextField>("aot_s09_input");
        Ensure(
            ReferenceEquals(foundInput, inputField),
            "MacVisualTreeQuery.FindByName<MacTextField> failed to locate aot_s09_input.");

        IReadOnlyList<MacElement> allElements = session.FindAll<MacElement>();
        Ensure(
            allElements.Count >= 5,
            $"MacVisualTreeQuery.FindAll<MacElement> expected >= 5 elements, actual {allElements.Count}.");

        string visualTreeDump = session.DumpVisualTree();
        Ensure(
            visualTreeDump.Contains("MacWindowRoot", StringComparison.Ordinal) &&
            visualTreeDump.Contains("aot_s09_input", StringComparison.Ordinal) &&
            visualTreeDump.Contains("aot_s09_button", StringComparison.Ordinal),
            "MacVisualTreeQuery.DumpVisualTree output missing expected visual tree nodes.");

        // Deterministic pointer click, text typing, F12 DevTools hotkey toggle, and virtual clock stepping.
        session.Click(inputField);
        Ensure(
            ReferenceEquals(session.FocusedElement, inputField),
            "MacTestSession.Click(MacTextField) did not focus target text field.");

        session.TypeText("Headless AOT");
        Ensure(
            string.Equals(inputField.Text, "Headless AOT", StringComparison.Ordinal),
            $"MacTestSession.TypeText mismatch: expected \"Headless AOT\", actual \"{inputField.Text}\".");

        session.Click(actionButton);
        Ensure(
            actionClicks == 1,
            $"MacTestSession.Click(MacPushButton) expected 1 click, actual {actionClicks}.");

        session.PressKey(MacKey.F12);
        Ensure(
            devTools.IsOpen && devTools.LastVisualTree.Count > 0,
            "MacTestSession.PressKey(MacKey.F12) did not open DevTools and populate visual tree snapshot.");

        session.PressKey(MacKey.F12);
        Ensure(
            !devTools.IsOpen,
            "Second MacTestSession.PressKey(MacKey.F12) did not toggle DevTools closed.");

        session.StepTime(0.5);
        Ensure(
            Math.Abs(session.VirtualClockSeconds - 0.5) < 0.0001,
            $"MacTestSession.StepTime(0.5) virtual clock mismatch: {session.VirtualClockSeconds}.");

        // Offscreen Skia 渲染API PNG snapshot + exact 0-pixel diff + 64-bit perceptual dHash check.
        byte[] pngA = session.RenderToPngBytes();
        Ensure(pngA.Length > 1024, $"Expected headless PNG byte length > 1024, actual {pngA.Length}.");
        for (int i = 0; i < PngMagicHeader.Length; i++)
        {
            Ensure(
                pngA[i] == PngMagicHeader[i],
                $"Invalid Series 0.9 PNG header byte at index {i}: expected 0x{PngMagicHeader[i]:X2}, got 0x{pngA[i]:X2}.");
        }

        MacImageDiffResult selfDiff = MacSnapshotAssert.ComparePngBytes(pngA, pngA);
        Ensure(
            selfDiff.DimensionsMatch &&
            selfDiff.TotalPixels > 0 &&
            selfDiff.DifferentPixels == 0 &&
            selfDiff.DifferentPixelRatio == 0.0 &&
            selfDiff.MaxChannelDelta == 0 &&
            selfDiff.IsMatch(maxDifferentPixelRatio: 0.0, maxChannelDelta: 0),
            $"MacSnapshotAssert.ComparePngBytes(pngA, pngA) expected 0 different pixels, actual {selfDiff}.");

        ulong hashA = MacSnapshotAssert.ComputePerceptualHash64(pngA);
        ulong hashB = MacSnapshotAssert.ComputePerceptualHash64(pngA);
        int hammingDistance = MacSnapshotAssert.HammingDistance(hashA, hashB);
        Ensure(
            hammingDistance == 0,
            $"MacSnapshotAssert.HammingDistance expected 0 for identical PNG bytes, actual {hammingDistance}.");

        // Built-in MacDevToolsOverlay lifecycle, zero-reflection property extraction, diagnostic overlays,
        // balanced canvas rendering (SaveDepth == 0), and clean close.
        devTools.Open();
        Ensure(devTools.IsOpen, "MacDevToolsOverlay.Open() did not open DevTools.");

        devTools.SelectElement(inputField);
        Ensure(
            ReferenceEquals(devTools.SelectedElement, inputField) &&
            devTools.LastInspectedProperties.Count > 0,
            "MacDevToolsOverlay.SelectElement did not select element or populate properties.");

        IReadOnlyList<MacDevToolsPropertyRow> extractedProps = MacDevToolsInspector.ExtractProperties(inputField);
        Ensure(
            extractedProps.Count >= 8 &&
            extractedProps.Count == devTools.LastInspectedProperties.Count,
            $"MacDevToolsInspector.ExtractProperties mismatch: count={extractedProps.Count}, overlayCount={devTools.LastInspectedProperties.Count}.");

        IReadOnlyList<MacDevToolsA11yRow> a11yPreview = MacDevToolsInspector.BuildAccessibilityPreview(session.Root);
        Ensure(
            a11yPreview.Count >= 4,
            $"MacDevToolsInspector.BuildAccessibilityPreview expected >= 4 rows, actual {a11yPreview.Count}.");

        devTools.ToggleLayoutBounds();
        devTools.ToggleDirtyRectHeatmap();
        devTools.TogglePerformanceHud();
        Ensure(
            devTools.ShowLayoutBounds &&
            devTools.ShowDirtyRectHeatmap &&
            devTools.ShowPerformanceHud &&
            devTools.HasVisualOverlay,
            "MacDevToolsOverlay diagnostic overlay toggles did not activate all overlays.");

        devTools.RecordDirtyRect(inputField.Bounds);
        Ensure(
            devTools.HasActiveAnimation,
            "MacDevToolsOverlay.HasActiveAnimation expected true after recording a dirty rect.");

        // Render across all 5 DevTools tabs and verify strictly balanced Save/Restore depth (SaveDepth == 0).
        MacDevToolsTab[] tabsToRender =
        {
            MacDevToolsTab.VisualTree,
            MacDevToolsTab.Properties,
            MacDevToolsTab.Events,
            MacDevToolsTab.Accessibility,
            MacDevToolsTab.Performance
        };
        for (int i = 0; i < tabsToRender.Length; i++)
        {
            devTools.ActiveTab = tabsToRender[i];
            RecordingCanvas devToolsCanvas = session.RenderToRecordingCanvas();
            Ensure(
                devToolsCanvas.SaveDepth == 0 && devToolsCanvas.Records.Count > 0,
                $"MacDevToolsOverlay balanced render failed on tab {tabsToRender[i]}: depth={devToolsCanvas.SaveDepth}, records={devToolsCanvas.Records.Count}.");
        }

        // Advance heatmap decay slightly and render a real Skia PNG with DevTools open.
        session.StepTime(0.1);
        byte[] devToolsPng = session.RenderToPngBytes();
        Ensure(devToolsPng.Length > 1024, $"Expected DevTools PNG byte length > 1024, actual {devToolsPng.Length}.");
        Ensure(
            !devTools.PanelBounds.IsEmpty,
            "MacDevToolsOverlay.PanelBounds remained empty after open render.");

        devTools.Close();
        Ensure(
            !devTools.IsOpen && devTools.PanelBounds.IsEmpty,
            "MacDevToolsOverlay.Close() did not close DevTools and clear PanelBounds.");

        return extractedProps.Count;
    }

    private static string VerifySeries09MacNotesAndFrameworkInfo()
    {
        // 23a. Reflection-free / AOT-safe MacFrameworkInfo metadata & diagnostic banner verification.
        string frameworkName = MacFrameworkInfo.Name;
        string frameworkVersion = MacFrameworkInfo.Version;
        Ensure(
            string.Equals(frameworkName, "MacUI.Sharp", StringComparison.Ordinal),
            $"Unexpected MacFrameworkInfo.Name: \"{frameworkName}\".");
        Ensure(
            !string.IsNullOrWhiteSpace(frameworkVersion) &&
            !frameworkVersion.Contains('+', StringComparison.Ordinal) &&
            !frameworkVersion.Contains(' ', StringComparison.Ordinal),
            $"Invalid MacFrameworkInfo.Version: \"{frameworkVersion}\".");
        Ensure(
            MacFrameworkInfo.SupportedTargetFrameworks.Count == 5 &&
            MacFrameworkInfo.SupportedPlatforms.Count == 2 &&
            MacFrameworkInfo.OfficialPackages.Count == 7,
            $"Unexpected MacFrameworkInfo metadata counts: tfms={MacFrameworkInfo.SupportedTargetFrameworks.Count}, platforms={MacFrameworkInfo.SupportedPlatforms.Count}, packages={MacFrameworkInfo.OfficialPackages.Count}.");

        string diagnosticBanner = MacFrameworkInfo.FormatDiagnosticBanner();
        Ensure(
            diagnosticBanner.Contains(frameworkName, StringComparison.Ordinal) &&
            diagnosticBanner.Contains(frameworkVersion, StringComparison.Ordinal),
            $"MacFrameworkInfo.FormatDiagnosticBanner() missing expected metadata: \"{diagnosticBanner}\".");

        // 23b. MacNotes NoteStore sample creation & zero-reflection JSON round-trip.
        NoteStore sampleStore = NoteStore.CreateSampleStore();
        Ensure(
            sampleStore.Folders.Count == 5 &&
            sampleStore.Notes.Count == 4 &&
            !sampleStore.HasUnsavedChanges,
            $"NoteStore.CreateSampleStore() unexpected state: folders={sampleStore.Folders.Count}, notes={sampleStore.Notes.Count}.");

        string savedJson = sampleStore.SaveToJson();
        Ensure(
            !string.IsNullOrWhiteSpace(savedJson) &&
            savedJson.Contains("\"notes\"", StringComparison.Ordinal),
            "NoteStore.SaveToJson() returned empty or invalid JSON.");

        var reloadedStore = new NoteStore();
        Ensure(
            reloadedStore.LoadFromJson(savedJson),
            "NoteStore.LoadFromJson() failed on serialized sample store.");
        Ensure(
            !reloadedStore.HasUnsavedChanges &&
            reloadedStore.Folders.Count == sampleStore.Folders.Count &&
            reloadedStore.Notes.Count == sampleStore.Notes.Count,
            $"NoteStore JSON round-trip count mismatch: folders={reloadedStore.Folders.Count}, notes={reloadedStore.Notes.Count}.");

        NoteDocument originalFirst = sampleStore.Notes[0];
        NoteDocument? reloadedFirst = reloadedStore.FindById(originalFirst.Id);
        Ensure(
            reloadedFirst is not null &&
            string.Equals(reloadedFirst.Title, originalFirst.Title, StringComparison.Ordinal) &&
            string.Equals(reloadedFirst.MarkdownBody, originalFirst.MarkdownBody, StringComparison.Ordinal) &&
            reloadedFirst.IsPinned == originalFirst.IsPinned &&
            reloadedFirst.Tags.Count == originalFirst.Tags.Count,
            "NoteStore JSON round-trip did not preserve note content losslessly.");
        Ensure(
            !reloadedStore.LoadFromJson("{ malformed"),
            "NoteStore.LoadFromJson() unexpectedly accepted malformed JSON.");

        // 23c. MacNotesViewModel MVVM workflows: create note, edit title/body, undo/redo, theme & language toggle.
        string previousLanguage = MacLocalization.Current.CurrentLanguage;
        try
        {
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;

            using var notesVm = new MacNotesViewModel(reloadedStore);
            Ensure(
                notesVm.VisibleNotes.Count == 4 && notesVm.SelectedNote is not null,
                $"MacNotesViewModel initialization failed: visible={notesVm.VisibleNotes.Count}.");

            NoteDocument createdNote = notesVm.CreateNewNote();
            Ensure(
                notesVm.Store.Notes.Count == 5 &&
                notesVm.SelectedNote is not null &&
                string.Equals(notesVm.SelectedNote.Id, createdNote.Id, StringComparison.Ordinal),
                "MacNotesViewModel.CreateNewNote() did not create and select the new note.");

            string initialTitle = createdNote.Title;
            string initialBody = createdNote.MarkdownBody;
            const string editedTitle = "NativeAOT 液态玻璃笔记 / AOT Note";
            const string editedBody =
                "# NativeAOT 液态玻璃笔记\n\n" +
                "```csharp\n" +
                "var version = MacFrameworkInfo.Version;\n" +
                "```\n\n" +
                "- [x] Zero-reflection Skia 渲染API\n";

            notesVm.UpdateActiveNoteTitle(editedTitle);
            notesVm.UpdateActiveNoteBody(editedBody);
            Ensure(
                string.Equals(createdNote.Title, editedTitle, StringComparison.Ordinal) &&
                string.Equals(notesVm.EditorTitle.Value, editedTitle, StringComparison.Ordinal) &&
                string.Equals(createdNote.MarkdownBody, editedBody, StringComparison.Ordinal) &&
                string.Equals(notesVm.EditorBody.Value, editedBody, StringComparison.Ordinal) &&
                notesVm.UndoHistory.UndoCount == 2,
                $"MacNotesViewModel title/body edit verification failed: undoCount={notesVm.UndoHistory.UndoCount}.");

            Ensure(notesVm.UndoCommand.CanExecute(null), "MacNotesViewModel.UndoCommand expected CanExecute == true.");
            notesVm.UndoCommand.Execute(null);
            Ensure(
                string.Equals(createdNote.MarkdownBody, initialBody, StringComparison.Ordinal) &&
                string.Equals(createdNote.Title, editedTitle, StringComparison.Ordinal) &&
                notesVm.RedoCommand.CanExecute(null),
                "MacNotesViewModel first undo did not restore original body.");

            notesVm.UndoCommand.Execute(null);
            Ensure(
                string.Equals(createdNote.Title, initialTitle, StringComparison.Ordinal) &&
                !notesVm.UndoCommand.CanExecute(null) &&
                notesVm.UndoHistory.RedoCount == 2,
                "MacNotesViewModel second undo did not restore original title.");

            notesVm.RedoCommand.Execute(null);
            Ensure(
                string.Equals(createdNote.Title, editedTitle, StringComparison.Ordinal),
                "MacNotesViewModel first redo did not restore edited title.");

            notesVm.RedoCommand.Execute(null);
            Ensure(
                string.Equals(createdNote.MarkdownBody, editedBody, StringComparison.Ordinal) &&
                !notesVm.RedoCommand.CanExecute(null),
                "MacNotesViewModel second redo did not restore edited body.");

            bool initialDark = notesVm.IsDarkMode.Value;
            notesVm.ToggleTheme();
            Ensure(
                notesVm.IsDarkMode.Value == !initialDark &&
                notesVm.CurrentTheme.IsDark == !initialDark,
                "MacNotesViewModel.ToggleTheme() did not flip theme mode.");

            bool initialChinese = notesVm.IsChinese;
            notesVm.ToggleLanguage();
            Ensure(
                notesVm.IsChinese == !initialChinese,
                "MacNotesViewModel.ToggleLanguage() did not switch active language.");

            // 23d. Host full 3-pane MacNotes window inside MacTestSession, render balanced RecordingCanvas,
            //      and verify MacAccessibilityTreeBuilder + MacDevToolsInspector under NativeAOT.
            MacWindowRoot notesRoot = MacNotesWindowFactory.CreateWindow(notesVm, enableDevTools: true);
            using var notesSession = MacTestSession.FromWindow(notesRoot, width: 1280f, height: 800f, dpiScale: 1f);

            RecordingCanvas notesCanvas = notesSession.RenderToRecordingCanvas();
            Ensure(
                notesCanvas.SaveDepth == 0 && notesCanvas.Records.Count > 0,
                $"MacNotes RecordingCanvas render failed: depth={notesCanvas.SaveDepth}, records={notesCanvas.Records.Count}.");

            MacMarkdownView? notesPreview = notesSession.FindByAutomationId<MacMarkdownView>("macnotes.preview.markdown");
            Ensure(
                notesPreview is not null &&
                notesPreview.Markdown.Contains("MacFrameworkInfo.Version", StringComparison.Ordinal) &&
                notesPreview.CodeBlockCount >= 1,
                "MacNotesWindowFactory did not synchronize edited Markdown body to MacMarkdownView.");

            // Exercise live ViewModel -> Window theme & language synchronization while hosted.
            notesVm.ToggleTheme();
            notesVm.ToggleLanguage();
            Ensure(
                notesRoot.Theme.IsDark == initialDark && notesVm.IsChinese == initialChinese,
                "MacNotes hosted window did not synchronize theme/language toggle round-trip.");

            RecordingCanvas roundTripCanvas = notesSession.RenderToRecordingCanvas();
            Ensure(
                roundTripCanvas.SaveDepth == 0 && roundTripCanvas.Records.Count > 0,
                $"MacNotes post-toggle RecordingCanvas render failed: depth={roundTripCanvas.SaveDepth}, records={roundTripCanvas.Records.Count}.");

            var notesA11yBuilder = new MacAccessibilityTreeBuilder(notesRoot);
            MacAccessibilityNode notesA11yTree = notesA11yBuilder.BuildAccessibilityTree();
            int notesA11yNodes = CountAccessibilityNodesAndAssertNoCustom(notesA11yTree);
            Ensure(
                notesA11yTree.Role == MacAccessibilityRole.Window && notesA11yNodes >= 20,
                $"MacNotes accessibility tree check failed: role={notesA11yTree.Role}, nodes={notesA11yNodes}.");

            IReadOnlyList<MacDevToolsVisualNode> notesVisualTree = MacDevToolsInspector.FlattenVisualTree(notesRoot);
            Ensure(
                notesVisualTree.Count >= 20 && ReferenceEquals(notesVisualTree[0].Element, notesRoot),
                $"MacDevToolsInspector.FlattenVisualTree on MacNotes failed: count={notesVisualTree.Count}.");

            IReadOnlyList<MacDevToolsPropertyRow> notesPreviewProps = MacDevToolsInspector.ExtractProperties(notesPreview!);
            Ensure(
                notesPreviewProps.Count >= 8,
                $"MacDevToolsInspector.ExtractProperties on MacNotes preview expected >= 8 rows, actual {notesPreviewProps.Count}.");

            IReadOnlyList<MacDevToolsA11yRow> notesA11yPreview = MacDevToolsInspector.BuildAccessibilityPreview(notesRoot);
            Ensure(
                notesA11yPreview.Count == notesA11yNodes,
                $"MacDevToolsInspector.BuildAccessibilityPreview count ({notesA11yPreview.Count}) differed from MacAccessibilityTreeBuilder ({notesA11yNodes}).");

            MacDevToolsOverlay? notesDevTools = notesRoot.DevToolsOverlay;
            Ensure(
                notesDevTools is not null && !notesDevTools.IsOpen,
                "MacNotesWindowFactory(enableDevTools: true) did not attach a closed DevTools overlay.");

            notesSession.PressKey(MacKey.F12);
            Ensure(
                notesDevTools!.IsOpen && notesDevTools.LastVisualTree.Count > 0,
                "MacNotes F12 DevTools failed to open.");

            RecordingCanvas notesDevToolsCanvas = notesSession.RenderToRecordingCanvas();
            Ensure(
                notesDevToolsCanvas.SaveDepth == 0 && notesDevToolsCanvas.Records.Count > 0,
                $"MacNotes F12 DevTools balanced render failed: depth={notesDevToolsCanvas.SaveDepth}, records={notesDevToolsCanvas.Records.Count}.");

            notesSession.PressKey(MacKey.F12);
            Ensure(!notesDevTools.IsOpen, "MacNotes second F12 key press did not close DevTools.");
        }
        finally
        {
            MacLocalization.Current.CurrentLanguage = previousLanguage;
        }

        return frameworkVersion;
    }

    private static int CountAccessibilityNodesAndAssertNoCustom(MacAccessibilityNode node)
    {
        Ensure(
            node.Role != MacAccessibilityRole.Custom,
            $"Accessibility node \"{node.Name}\" (id={node.RuntimeId}) resolved to MacAccessibilityRole.Custom.");

        int count = 1;
        for (int i = 0; i < node.Children.Count; i++)
            count += CountAccessibilityNodesAndAssertNoCustom(node.Children[i]);
        return count;
    }

    private static MacAccessibilityNode? FindAccessibilityNodeByRuntimeId(MacAccessibilityNode node, int runtimeId)
    {
        if (node.RuntimeId == runtimeId)
            return node;

        for (int i = 0; i < node.Children.Count; i++)
        {
            MacAccessibilityNode? found = FindAccessibilityNodeByRuntimeId(node.Children[i], runtimeId);
            if (found is not null)
                return found;
        }

        return null;
    }

    private static (int FragmentCount, bool SawGridPattern, bool SawTextPattern) InspectUiaFragments(
        IRawElementProviderFragment root,
        int maxCount)
    {
        int count = 0;
        bool sawGridPattern = false;
        bool sawTextPattern = false;
        var stack = new Stack<IRawElementProviderFragment>(32);
        stack.Push(root);
        while (stack.Count > 0 && count < maxCount)
        {
            IRawElementProviderFragment current = stack.Pop();
            count++;

            if (current is IRawElementProviderSimple simple)
            {
                _ = simple.GetPropertyValue(Win32AccessibilityProvider.UiaControlTypePropertyId);
                if (!sawGridPattern &&
                    simple.GetPatternProvider(Win32AccessibilityProvider.UiaGridPatternId) is IGridProvider gridPattern &&
                    gridPattern.RowCount > 0 &&
                    gridPattern.ColumnCount > 0)
                {
                    sawGridPattern = true;
                }

                if (!sawTextPattern &&
                    simple.GetPatternProvider(Win32AccessibilityProvider.UiaTextPatternId) is ITextProvider textPattern &&
                    textPattern.DocumentRange is not null)
                {
                    sawTextPattern = true;
                }
            }

            IRawElementProviderFragment? child = current.Navigate(UiaNavigateDirection.FirstChild);
            while (child is not null && count + stack.Count < maxCount)
            {
                stack.Push(child);
                child = child.Navigate(UiaNavigateDirection.NextSibling);
            }
        }

        return (count, sawGridPattern, sawTextPattern);
    }

    private static int CountAtSpiNodes(AtSpiAccessibleNode node)
    {
        int count = 1;
        for (int i = 0; i < node.Children.Count; i++)
            count += CountAtSpiNodes(node.Children[i]);
        return count;
    }

    private static void DrawSeries06VectorCard(IMacCanvas canvas, MacSize size, MacSvgDocument doc)
    {
        canvas.DrawRoundRect(
            new MacRect(6f, 6f, size.Width - 12f, size.Height - 12f),
            new MacCornerRadius(12f),
            new MacSolidBrush(MacColor.FromHex("#FFFFFF")),
            stroke: MacColor.FromHex("#D1D1D6"),
            strokeWidth: 1f);
        doc.Render(canvas, new MacRect(16f, 16f, 72f, 72f));
        canvas.DrawEllipse(
            new MacRect(104f, 24f, 56f, 56f),
            new MacSolidBrush(MacColor.FromHex("#0A84FF")));
    }

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class SmokeViewModel : MacBindableObject
    {
        private string _displayName = "MacUI.Sharp NativeAOT";
        private string _status = "等待 NativeAOT 验收 / Pending";

        public string DisplayName
        {
            get => _displayName;
            set => SetProperty(ref _displayName, value);
        }

        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }
    }

    private sealed class SmokeGridRow
    {
        public SmokeGridRow(string module, string renderer, string status)
        {
            Module = module;
            Renderer = renderer;
            Status = status;
        }

        public string Module { get; }
        public string Renderer { get; }
        public string Status { get; }
    }

    private sealed class EnterpriseGridRow
    {
        public EnterpriseGridRow(string service, string region, bool active)
        {
            Service = service;
            Region = region;
            Active = active;
        }

        public string Service { get; }
        public string Region { get; }
        public bool Active { get; set; }
    }

    private sealed class SmokeInspectTarget
    {
        public string Title { get; set; } = "Glass Panel";
        public double BlurRadius { get; set; } = 28.0;
        public bool UseSquircle { get; set; } = true;
        public string Quality { get; set; } = "High";
    }
}
