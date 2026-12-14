using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;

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

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"AOT_SMOKE_OK bytes={pngBytes.Length} icons={allIcons.Count}"));
        return 0;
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
