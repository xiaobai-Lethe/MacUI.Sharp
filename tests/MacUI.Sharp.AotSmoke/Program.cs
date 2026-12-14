using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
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

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"AOT_SMOKE_OK bytes={pngBytes.Length} icons={allIcons.Count} webp={webpLength} svg={svgLength} pdf={pdfLength} bidi={bidiRunCount} wl={wlIfaces} ime={imeClauseCount} incr={incrChunkCount}"));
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
}
