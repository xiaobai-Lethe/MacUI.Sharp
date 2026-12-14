using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

/// <summary>
/// Page 14: Pro Studio &amp; Experimental Labs showcasing experimental macOS Genie Effect window transitions,
/// native desktop system tray integration, and all 8 newly added developer/workspace controls:
/// <see cref="MacCodeEditor"/>, <see cref="MacKeyRecorder"/>, <see cref="MacPropertyGrid"/>,
/// <see cref="MacSvgIcon"/>, <see cref="MacCascader"/>, <see cref="MacColumnView"/>,
/// <see cref="MacSplitView"/>, <see cref="MacStatusBar"/>, plus bidirectional smooth
/// <see cref="MacScrollViewer"/> and horizontal <see cref="MacScrollBar"/>.
/// </summary>
public static class ProStudioPage
{
    private sealed class AttachedWindowRefreshSlot
    {
        public Action? Refresh;
    }

    private static readonly ConditionalWeakTable<MacWindowRoot, AttachedWindowRefreshSlot> WindowRefreshSlots = new();

    /// <summary>
    /// Synchronizes the Pro Studio multi-monitor and advanced window controls card with the
    /// live <see cref="MacWindowRoot.AttachedWindow"/> after platform window attachment.
    /// </summary>
    internal static void RefreshAttachedWindowState(MacWindowRoot? root)
    {
        if (root == null)
            return;

        if (WindowRefreshSlots.TryGetValue(root, out AttachedWindowRefreshSlot? slot))
            slot.Refresh?.Invoke();
    }

    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();

        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("进阶控件与实验功能", "Pro & Experimental"),
            DemoStrings.T(
                "体验 V0.5 342 矢量图标库、应用内拖拽与富剪贴板、MacForm 异步校验与多显示器窗口控制，以及过渡动画实验室、彩色 SVG、代码编辑器与三栏布局。",
                "Explore V0.5 342-icon catalog, in-app drag & drop, rich clipboard, MacForm async validation, multi-monitor window controls, plus Transition Studio, full-color SVG, code editor, and split panes.")));

        page.Add(BuildV05IconGalleryCard(ctx));
        page.Add(BuildV05DragDropAndRichClipboardCard(ctx));
        page.Add(BuildV05FormAndAsyncCommandCard(ctx));
        page.Add(BuildV05ScreenAndWindowControlsCard(ctx));
        page.Add(BuildTransitionAnimationStudioCard(ctx));
        page.Add(BuildWindowMinimizeAndMaximizeCard(ctx));
        page.Add(BuildV02PlatformAndEngineCard(ctx));
        page.Add(BuildExperimentalGenieCard(ctx));
        page.Add(BuildCodeEditorAndKeyRecorderCard(ctx));
        page.Add(BuildPropertyGridAndSvgStudioCard(ctx));
        page.Add(BuildCascaderAndColumnViewCard(ctx));
        page.Add(BuildSplitWorkspaceAndStatusBarCard(ctx));

        return page;
    }

    // =========================================================================
    // V0.5 Showcase Card 1: 342-Icon Searchable Vector Gallery
    // =========================================================================
    private static MacElement BuildV05IconGalleryCard(DemoContext ctx)
    {
        int totalIconCount = MacIconCatalog.All.Count;
        string currentQuery = string.Empty;
        MacIconCategory? selectedCategory = null;

        var searchField = new MacSearchField(
            DemoStrings.F("搜索 {0} 个图标名称或关键词（如 lock、chart、git）...", "Search {0} icons or keywords (e.g. lock, chart, git)...", totalIconCount))
        {
            Size = ControlSize.Small
        };

        var categoryPicker = new MacPopUpButton(
            DemoStrings.T("选择图标分类", "Category"),
            ControlSize.Small)
        {
            MinWidth = 176f
        };

        categoryPicker
            .AddItem(new MacSelectOption("all", DemoStrings.F("全部分类 ({0})", "All Categories ({0})", totalIconCount), Icon: MacIconGlyph.LayoutGrid))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.General), GetIconCategoryLabel(MacIconCategory.General), Icon: MacIconGlyph.Sparkles))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.Navigation), GetIconCategoryLabel(MacIconCategory.Navigation), Icon: MacIconGlyph.Compass))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.Files), GetIconCategoryLabel(MacIconCategory.Files), Icon: MacIconGlyph.Folder))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.Editing), GetIconCategoryLabel(MacIconCategory.Editing), Icon: MacIconGlyph.Edit))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.Media), GetIconCategoryLabel(MacIconCategory.Media), Icon: MacIconGlyph.Image))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.Communication), GetIconCategoryLabel(MacIconCategory.Communication), Icon: MacIconGlyph.Mail))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.Developer), GetIconCategoryLabel(MacIconCategory.Developer), Icon: MacIconGlyph.Code))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.Security), GetIconCategoryLabel(MacIconCategory.Security), Icon: MacIconGlyph.ShieldCheck))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.TimeAndWeather), GetIconCategoryLabel(MacIconCategory.TimeAndWeather), Icon: MacIconGlyph.Clock))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.DataAndLayout), GetIconCategoryLabel(MacIconCategory.DataAndLayout), Icon: MacIconGlyph.BarChart2))
            .AddItem(new MacSelectOption(nameof(MacIconCategory.DevicesAndCommerce), GetIconCategoryLabel(MacIconCategory.DevicesAndCommerce), Icon: MacIconGlyph.Monitor));
        categoryPicker.SelectedIndex = 0;

        var matchCountChip = new DemoChrome.StatusChip(
            DemoStrings.F("{0} / {1} 个图标", "{0} / {1} icons", totalIconCount, totalIconCount),
            highlight: true);

        var selectedSnippetLabel = new MacLabel(
            DemoStrings.T(
                "点击下方任意图标，即可复制 MacIconGlyph.<Name> 代码片段到系统剪贴板。",
                "Click any vector icon below to copy its MacIconGlyph.<Name> snippet to the clipboard."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var iconGrid = new IconCatalogGridElement(MacIconCatalog.All);
        var galleryScroll = new MacScrollViewer
        {
            Content = iconGrid,
            Height = 206f,
            HorizontalScrollEnabled = false,
            VerticalScrollEnabled = true
        };

        void ApplyFilter()
        {
            IReadOnlyList<MacIconMetadata> results = MacIconCatalog.Search(currentQuery, selectedCategory);
            iconGrid.SetItems(results);
            galleryScroll.ScrollTo(0f);
            matchCountChip.Text = DemoStrings.F("{0} / {1} 个图标", "{0} / {1} icons", results.Count, totalIconCount);
        }

        searchField.TextChanged += query =>
        {
            currentQuery = query ?? string.Empty;
            ApplyFilter();
        };

        categoryPicker.SelectionChanged += option =>
        {
            if (option == null || string.Equals(option.Value, "all", StringComparison.OrdinalIgnoreCase))
            {
                selectedCategory = null;
            }
            else if (Enum.TryParse<MacIconCategory>(option.Value, ignoreCase: true, out MacIconCategory parsed))
            {
                selectedCategory = parsed;
            }
            else
            {
                selectedCategory = null;
            }

            ApplyFilter();
        };

        iconGrid.IconClicked += meta =>
        {
            string snippet = "MacIconGlyph." + meta.Name;
            try
            {
                ctx.Root.Clipboard.SetText(snippet);
            }
            catch
            {
                // Keep UI responsive even if the OS clipboard is momentarily locked.
            }

            string keywordsPreview = meta.Keywords.Count > 0
                ? string.Join(", ", meta.Keywords)
                : meta.Category.ToString();

            selectedSnippetLabel.Text = DemoStrings.F(
                "已复制：{0}  ·  分类：{1}  ·  关键词：{2}",
                "Copied: {0}  ·  Category: {1}  ·  Keywords: {2}",
                snippet,
                GetIconCategoryLabel(meta.Category),
                keywordsPreview);

            ctx.ToastManager.Success(DemoStrings.F(
                "已复制 {0} 到剪贴板。",
                "Copied {0} to clipboard.",
                snippet));
        };

        var filterGrid = new MacGrid { ColumnSpacing = 10f };
        filterGrid.Columns.Add(MacGridLength.Star(1f));
        filterGrid.Columns.Add(MacGridLength.Auto);
        filterGrid.Columns.Add(MacGridLength.Auto);
        filterGrid.Rows.Add(MacGridLength.Auto);
        filterGrid.Add(searchField, 0, 0);
        filterGrid.Add(categoryPicker, 0, 1);
        filterGrid.Add(matchCountChip, 0, 2);

        var galleryFrame = new ThemedSurfaceBox(galleryScroll, cornerRadius: 10f, useSubtleTint: true)
        {
            ClipToBounds = true,
            Padding = new MacThickness(6f)
        };

        var headerRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacTag("V0.5", MacTagColor.Purple, icon: MacIconGlyph.Sparkles),
            new MacTag(DemoStrings.F("{0} 个内置矢量图标", "{0} Vector Glyphs", totalIconCount), MacTagColor.Blue, icon: MacIconGlyph.LayoutGrid),
            new MacTag(DemoStrings.T("零反射 AOT 检索", "AOT-Safe Search"), MacTagColor.Green));

        var cardBody = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
            headerRow,
            filterGrid,
            galleryFrame,
            selectedSnippetLabel);

        return new MacCard(
            DemoStrings.F("V0.5 内置矢量图标库（{0} 枚可检索图标）", "V0.5 Built-in Icon Gallery ({0} Searchable Glyphs)", totalIconCount),
            DemoStrings.T(
                "基于 MacIconCatalog.Search 与 MacGlyphPaths.DrawGlyph 实时渲染与按需虚拟化绘制，点击任意图标一键复制枚举代码",
                "Live-filtered via MacIconCatalog.Search and rendered crisply via MacGlyphPaths.DrawGlyph — click any icon to copy its enum snippet"))
        {
            Content = cardBody
        };
    }

    private static string GetIconCategoryLabel(MacIconCategory category) => category switch
    {
        MacIconCategory.General => DemoStrings.T("通用基础", "General"),
        MacIconCategory.Navigation => DemoStrings.T("导航与箭头", "Navigation"),
        MacIconCategory.Files => DemoStrings.T("文件与存储", "Files"),
        MacIconCategory.Editing => DemoStrings.T("编辑与排版", "Editing"),
        MacIconCategory.Media => DemoStrings.T("媒体与音视频", "Media"),
        MacIconCategory.Communication => DemoStrings.T("通讯与社交", "Communication"),
        MacIconCategory.Developer => DemoStrings.T("开发与技术", "Developer"),
        MacIconCategory.Security => DemoStrings.T("安全与状态", "Security"),
        MacIconCategory.TimeAndWeather => DemoStrings.T("时间与天气", "Time & Weather"),
        MacIconCategory.DataAndLayout => DemoStrings.T("数据与布局", "Data & Layout"),
        MacIconCategory.DevicesAndCommerce => DemoStrings.T("设备与商业", "Devices & Commerce"),
        _ => category.ToString()
    };

    // =========================================================================
    // V0.5 Showcase Card 2: In-App Drag & Drop + Rich Clipboard (IRichClipboard)
    // =========================================================================
    private static MacElement BuildV05DragDropAndRichClipboardCard(DemoContext ctx)
    {
        // --- Left Tile: In-App Drag & Drop with MacDragDrop.BeginPendingDrag & AllowDrop ---
        var dragReadout = new MacLabel(
            DemoStrings.T(
                "按住上方任一筹码拖入放置区（同样支持从系统直接拖入文件）；拖拽时按住 Ctrl / Alt 可实时切换 Copy / Link 效果。",
                "Drag any chip above into the drop zone (external OS drops also work); hold Ctrl / Alt while dragging to switch Copy / Link effects."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var chipSpec = new DraggablePayloadChip(
            label: DemoStrings.T("设计规范卡片", "Design Spec"),
            icon: MacIconGlyph.FileText,
            dataFactory: () => new MacDataObject
            {
                Text = "MacUI.Sharp V0.5 Liquid Glass Spec",
                Html = "<strong>MacUI.Sharp V0.5</strong> &mdash; <em>Liquid Glass &amp; Sequoia</em>"
            },
            allowedEffects: MacDragDropEffects.Copy | MacDragDropEffects.Move,
            previewLabel: DemoStrings.T("设计规范卡片", "Design Spec"));

        var chipArtwork = new DraggablePayloadChip(
            label: DemoStrings.T("极光位图素材", "Aurora Bitmap"),
            icon: MacIconGlyph.Image,
            dataFactory: () => new MacDataObject
            {
                Text = "macOS-Tahoe-Aurora.png (64x64)",
                Image = DemoChrome.CreateProceduralAuroraImage(64, 64, "drag-aurora.png")
            },
            allowedEffects: MacDragDropEffects.Copy,
            previewLabel: "macOS-Tahoe-Aurora.png");

        var chipFiles = new DraggablePayloadChip(
            label: DemoStrings.T("项目文件引用", "Project Files"),
            icon: MacIconGlyph.Folder,
            dataFactory: () => new MacDataObject
            {
                Text = "MacUI.Sharp.sln",
                Files = new[] { "MacUI.Sharp.sln", "README.md" }
            },
            allowedEffects: MacDragDropEffects.Copy | MacDragDropEffects.Link,
            previewLabel: "MacUI.Sharp.sln (+1)");

        var chipWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(chipSpec, chipArtwork, chipFiles);

        var dropZone = new InteractiveDropZone();
        dropZone.PayloadDropped += (summary, effect) =>
        {
            dragReadout.Text = DemoStrings.F(
                "已接收放置（效果：{0}）：{1}",
                "Dropped ({0}): {1}",
                effect.ToString(),
                summary);
            ctx.ToastManager.Success(DemoStrings.F(
                "放置成功 [{0}]：{1}",
                "Drop accepted [{0}]: {1}",
                effect.ToString(),
                summary));
        };

        var dragDropTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("应用内拖拽与放置", "In-App Drag & Drop"), MacTypographyRole.Headline),
                    new MacTag("MacDragDrop", MacTagColor.Blue, icon: MacIconGlyph.Move)),
                chipWrap,
                dropZone,
                dragReadout),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Right Tile: Rich Clipboard (IRichClipboard HTML / Image / Text / Files) ---
        var textFormatTag = new MacTag("Text", MacTagColor.Neutral);
        var htmlFormatTag = new MacTag("HTML", MacTagColor.Neutral);
        var imageFormatTag = new MacTag("Image", MacTagColor.Neutral);
        var filesFormatTag = new MacTag("Files", MacTagColor.Neutral);

        var clipboardPreviewImage = new MacImage(null, MacImageStretch.UniformToFill)
        {
            Width = 48f,
            Height = 48f,
            CornerRadius = new MacCornerRadius(10f),
            UseSquircle = true
        };

        var clipboardReadout = new MacLabel(
            DemoStrings.T(
                "点击上方按钮写入 HTML / 图像 / 多格式数据，再点击「检查剪贴板」查看 IRichClipboard 实时内容。",
                "Write HTML, Image, or Multi-Format data above, then click Inspect Clipboard to read live IRichClipboard contents."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void InspectClipboard(bool showToast)
        {
            try
            {
                IMacClipboard clip = ctx.Root.Clipboard;
                bool hasText = clip.ContainsText();
                bool hasHtml = false;
                bool hasImage = false;
                bool hasFiles = false;

                string? textVal = hasText ? clip.GetText() : null;
                string? htmlVal = null;
                MacImageSource? imgVal = null;
                IReadOnlyList<string>? filesVal = null;

                if (clip is IRichClipboard rich)
                {
                    hasHtml = rich.ContainsHtml();
                    hasImage = rich.ContainsImage();
                    hasFiles = rich.ContainsFiles();

                    if (hasHtml) htmlVal = rich.GetHtml();
                    if (hasImage) imgVal = rich.GetImage();
                    if (hasFiles) filesVal = rich.GetFiles();
                }

                textFormatTag.TagColor = hasText ? MacTagColor.Green : MacTagColor.Neutral;
                htmlFormatTag.TagColor = hasHtml ? MacTagColor.Purple : MacTagColor.Neutral;
                imageFormatTag.TagColor = hasImage ? MacTagColor.Blue : MacTagColor.Neutral;
                filesFormatTag.TagColor = hasFiles ? MacTagColor.Orange : MacTagColor.Neutral;

                clipboardPreviewImage.Source = imgVal;

                var parts = new List<string>(4);
                if (!string.IsNullOrEmpty(textVal))
                {
                    string singleLine = textVal!.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    if (singleLine.Length > 48)
                        singleLine = singleLine.Substring(0, 47) + "…";
                    parts.Add("Text: \"" + singleLine + "\"");
                }
                if (!string.IsNullOrEmpty(htmlVal))
                {
                    string htmlTrim = htmlVal!.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    if (htmlTrim.Length > 48)
                        htmlTrim = htmlTrim.Substring(0, 47) + "…";
                    parts.Add("HTML: " + htmlTrim);
                }
                if (imgVal != null)
                {
                    string imgDesc = imgVal.PixelWidth > 0 && imgVal.PixelHeight > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0}x{1} px", imgVal.PixelWidth, imgVal.PixelHeight)
                        : string.Format(CultureInfo.InvariantCulture, "{0} B PNG", imgVal.EncodedBytes?.Length ?? 0);
                    parts.Add("Image: " + imgDesc);
                }
                if (filesVal != null && filesVal.Count > 0)
                {
                    parts.Add(DemoStrings.F("Files: {0} 项", "Files: {0} item(s)", filesVal.Count));
                }

                clipboardReadout.Text = parts.Count > 0
                    ? string.Join("  ·  ", parts)
                    : DemoStrings.T("当前剪贴板为空，或未包含受支持的富格式。", "Clipboard is currently empty or contains no supported rich format.");

                if (showToast)
                {
                    ctx.ToastManager.Show(
                        DemoStrings.F(
                            "已读取剪贴板：Text={0} · HTML={1} · Image={2} · Files={3}",
                            "Clipboard inspected: Text={0} · HTML={1} · Image={2} · Files={3}",
                            hasText ? "✓" : "–",
                            hasHtml ? "✓" : "–",
                            hasImage ? "✓" : "–",
                            hasFiles ? "✓" : "–"),
                        MacAlertSeverity.Info,
                        2.4);
                }
            }
            catch (Exception ex)
            {
                clipboardReadout.Text = ex.Message;
                if (showToast)
                    ctx.ToastManager.Warning(ex.Message);
            }
        }

        var copyHtmlBtn = new MacPushButton(
            DemoStrings.T("复制 HTML", "Copy HTML"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Code
        };
        copyHtmlBtn.Clicked += () =>
        {
            const string sampleHtml = "<b>MacUI.Sharp V0.5</b> &mdash; <i>Liquid Glass &amp; Sequoia</i>";
            const string samplePlain = "MacUI.Sharp V0.5 — Liquid Glass & Sequoia";
            try
            {
                if (ctx.Root.Clipboard is IRichClipboard rich)
                    rich.SetHtml(sampleHtml, samplePlain);
                else
                    ctx.Root.Clipboard.SetText(samplePlain);

                InspectClipboard(showToast: false);
                ctx.ToastManager.Success(DemoStrings.T("已写入富文本 HTML 与纯文本回退到剪贴板。", "Copied HTML + plain text fallback to clipboard."));
            }
            catch (Exception ex)
            {
                ctx.ToastManager.Warning(ex.Message);
            }
        };

        var copyImageBtn = new MacPushButton(
            DemoStrings.T("复制图像", "Copy Image"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Image
        };
        copyImageBtn.Clicked += () =>
        {
            try
            {
                MacImageSource aurora = DemoChrome.CreateProceduralAuroraImage(64, 64, "clipboard-aurora.png");
                if (ctx.Root.Clipboard is IRichClipboard rich)
                {
                    rich.SetImage(aurora);
                    InspectClipboard(showToast: false);
                    ctx.ToastManager.Success(DemoStrings.T("已将 64×64 极光位图写入系统剪贴板。", "Copied 64×64 aurora bitmap to clipboard."));
                }
                else
                {
                    ctx.ToastManager.Warning(DemoStrings.T("当前剪贴板提供程序不支持图像写入。", "Current clipboard provider does not implement IRichClipboard."));
                }
            }
            catch (Exception ex)
            {
                ctx.ToastManager.Warning(ex.Message);
            }
        };

        var copyBundleBtn = new MacPushButton(
            DemoStrings.T("复制多格式包", "Copy Multi-Format"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.ClipboardCopy
        };
        copyBundleBtn.Clicked += () =>
        {
            try
            {
                var bundle = new MacDataObject
                {
                    Text = "MacUI.Sharp V0.5 Multi-Format Bundle",
                    Html = "<span style=\"color:#007AFF\"><b>MacUI.Sharp V0.5</b> Multi-Format</span>",
                    Image = DemoChrome.CreateProceduralAuroraImage(64, 64, "bundle-aurora.png")
                };

                if (ctx.Root.Clipboard is IRichClipboard rich)
                    rich.SetDataObject(bundle);
                else
                    ctx.Root.Clipboard.SetText(bundle.Text ?? string.Empty);

                InspectClipboard(showToast: false);
                ctx.ToastManager.Success(DemoStrings.T("已将 Text + HTML + Image 复合数据写入剪贴板。", "Copied multi-format Text + HTML + Image bundle to clipboard."));
            }
            catch (Exception ex)
            {
                ctx.ToastManager.Warning(ex.Message);
            }
        };

        var inspectBtn = new MacPushButton(
            DemoStrings.T("检查剪贴板", "Inspect Clipboard"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Search
        };
        inspectBtn.Clicked += () => InspectClipboard(showToast: true);

        var clipActionWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(copyHtmlBtn, copyImageBtn, copyBundleBtn, inspectBtn);

        var formatBadgeWrap = new MacWrapPanel(MacOrientation.Horizontal, 6f, 6f)
            .AddRange(textFormatTag, htmlFormatTag, imageFormatTag, filesFormatTag);

        var previewRowGrid = new MacGrid { ColumnSpacing = 12f };
        previewRowGrid.Columns.Add(MacGridLength.Auto);
        previewRowGrid.Columns.Add(MacGridLength.Star(1f));
        previewRowGrid.Rows.Add(MacGridLength.Auto);
        previewRowGrid.Add(clipboardPreviewImage, 0, 0);
        previewRowGrid.Add(
            new MacStackPanel(MacOrientation.Vertical, 6f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(formatBadgeWrap, clipboardReadout),
            0, 1);

        var richClipboardTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("富剪贴板与格式检测", "Rich Clipboard Inspector"), MacTypographyRole.Headline),
                    new MacTag("IRichClipboard", MacTagColor.Purple, icon: MacIconGlyph.Clipboard)),
                clipActionWrap,
                previewRowGrid),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        return new MacCard(
            DemoStrings.T("V0.5 应用内拖拽与富剪贴板", "V0.5 In-App Drag & Drop & Rich Clipboard"),
            DemoStrings.T(
                "基于 MacDragDrop.BeginPendingDrag / AllowDrop 实现零卡顿悬浮毛玻璃拖拽预览，并支持 HTML、位图与多格式剪贴板读写",
                "Liquid-Glass floating drag previews via MacDragDrop.BeginPendingDrag & AllowDrop, paired with multi-format IRichClipboard HTML/Image/Text support"))
        {
            Content = DemoChrome.CreateTwoColumnGrid(dragDropTile, richClipboardTile, 14f)
        };
    }

    // =========================================================================
    // V0.5 Showcase Card 3: MacForm + MacAsyncRelayCommand Live Validation
    // =========================================================================
    private static MacElement BuildV05FormAndAsyncCommandCard(DemoContext ctx)
    {
        var nameInput = new MacTextField(
            DemoStrings.T("请输入姓名（至少 2 个字符）", "Enter full name (min 2 chars)"))
        {
            Text = DemoStrings.T("林晓明", "Alex Chen")
        };

        var emailInput = new MacTextField(
            DemoStrings.T("请输入工作邮箱（如 alex@macui.dev）", "Enter work email (e.g. alex@macui.dev)"))
        {
            Text = "alex.chen@macui.dev"
        };

        Func<string?, bool> emailRegexRule = MacValidationRules.Pattern(@"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$");

        var nameValidator = new MacValidator<string>()
            .AddRule(value => MacValidationRules.Required(value), DemoStrings.T("开发者姓名不能为空。", "Developer name is required."))
            .AddRule(value => MacValidationRules.MinLength(value, 2), DemoStrings.T("姓名长度至少需要 2 个字符。", "Name must be at least 2 characters."));

        var emailValidator = new MacValidator<string>()
            .AddRule(value => MacValidationRules.Required(value), DemoStrings.T("工作邮箱不能为空。", "Work email is required."))
            .AddRule(value => MacValidationRules.Email(value), DemoStrings.T("请输入格式正确的邮箱地址。", "Please enter a valid email address."))
            .AddRule(value => emailRegexRule(value), DemoStrings.T("邮箱域名必须包含有效后缀（如 .dev / .com）。", "Email domain must contain a valid TLD (e.g. .dev / .com)."));

        var form = new MacForm(spacing: 10f)
        {
            ValidateOnChange = true
        };

        var nameField = new MacFormField(
            label: DemoStrings.T("开发者姓名", "Developer Name"),
            input: nameInput,
            isRequired: true,
            validator: () => nameValidator.Validate(nameInput.Text),
            hint: DemoStrings.T("必填项 · 实时响应输入变化", "Required · validates live as you type"));

        var emailField = new MacFormField(
            label: DemoStrings.T("工作邮箱", "Work Email"),
            input: emailInput,
            isRequired: true,
            validator: () => emailValidator.Validate(emailInput.Text),
            hint: DemoStrings.T("使用 MacValidationRules.Email 与正则规则联动校验", "Validated via MacValidationRules.Email & regex pattern"));

        form.AddField(nameField);
        form.AddField(emailField);

        var statusChip = new DemoChrome.StatusChip(
            DemoStrings.T("就绪 · 校验通过", "Ready · Valid"),
            highlight: true);

        var dirtyTag = new MacTag(DemoStrings.T("未修改", "Clean"), MacTagColor.Neutral);
        var runningTag = new MacTag("IsRunning: false", MacTagColor.Neutral);

        var resultLabel = new MacLabel(
            DemoStrings.T(
                "点击「异步提交」触发 900 ms 模拟请求，MacAsyncRelayCommand 会在执行期间自动禁用按钮以防止重复重入提交。",
                "Click Submit Async to run a 900 ms async task — MacAsyncRelayCommand automatically guards re-entrancy via IsRunning."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        int completedSubmits = 0;
        var lifecycleSync = new object();
        CancellationTokenSource? pageLifecycleCts = new CancellationTokenSource();
        int lifecycleGeneration = 0;
        bool isDetached = false;

        int CaptureLifecycleState(out bool detachedNow)
        {
            lock (lifecycleSync)
            {
                detachedNow = isDetached;
                return lifecycleGeneration;
            }
        }

        bool IsLifecycleActive(int expectedGeneration)
        {
            lock (lifecycleSync)
                return !isDetached && lifecycleGeneration == expectedGeneration;
        }

        bool TryCreateLinkedSubmissionCts(
            CancellationToken commandToken,
            out CancellationTokenSource? linkedCts,
            out int submitGeneration)
        {
            lock (lifecycleSync)
            {
                if (isDetached || pageLifecycleCts == null || pageLifecycleCts.IsCancellationRequested)
                {
                    linkedCts = null;
                    submitGeneration = lifecycleGeneration;
                    return false;
                }

                linkedCts = CancellationTokenSource.CreateLinkedTokenSource(commandToken, pageLifecycleCts.Token);
                submitGeneration = lifecycleGeneration;
                return true;
            }
        }

        var submitCommand = new MacAsyncRelayCommand(
            execute: async ct =>
            {
                if (!TryCreateLinkedSubmissionCts(ct, out CancellationTokenSource? linkedCts, out int submitGeneration) ||
                    linkedCts == null)
                {
                    return;
                }

                using (linkedCts)
                {
                    CancellationToken token = linkedCts.Token;
                    bool ok = await form.TrySubmitAsync(token);
                    if (token.IsCancellationRequested || !IsLifecycleActive(submitGeneration))
                        return;

                    if (!ok)
                    {
                        MacDispatcher.Post(() =>
                        {
                            if (!IsLifecycleActive(submitGeneration))
                                return;

                            statusChip.Text = DemoStrings.F("校验失败 ({0})", "Invalid ({0})", form.Errors.Count);
                            resultLabel.Text = DemoStrings.T(
                                "表单校验未通过：已自动定位并聚焦首个错误字段。",
                                "Validation failed: automatically focused the first invalid field.");
                            ctx.ToastManager.Warning(DemoStrings.T("请先修正标红的表单校验错误。", "Please resolve the highlighted validation errors first."));
                        });
                        return;
                    }

                    MacDispatcher.Post(() =>
                    {
                        if (!IsLifecycleActive(submitGeneration))
                            return;

                        resultLabel.Text = DemoStrings.T(
                            "异步提交执行中（900 ms）… IsRunning = true 已自动锁定按钮防止重入，可随时点击「取消」。",
                            "Submitting asynchronously (900 ms)... IsRunning = true locks re-entrancy; click Cancel anytime.");
                    });

                    await Task.Delay(900, token);
                    if (token.IsCancellationRequested || !IsLifecycleActive(submitGeneration))
                        return;

                    int count = Interlocked.Increment(ref completedSubmits);

                    MacDispatcher.Post(() =>
                    {
                        if (!IsLifecycleActive(submitGeneration) || token.IsCancellationRequested)
                            return;

                        string finalName = nameInput.Text.Trim();
                        string finalEmail = emailInput.Text.Trim();
                        form.ResetDirty();
                        statusChip.Text = DemoStrings.F("已提交 #{0}", "Submitted #{0}", count);
                        resultLabel.Text = DemoStrings.F(
                            "第 {0} 次异步提交成功：{1} <{2}>（零重入 · 表单脏状态已重置）",
                            "Async submission #{0} succeeded: {1} <{2}> (re-entrancy guarded · dirty state reset)",
                            count,
                            finalName,
                            finalEmail);
                        ctx.ToastManager.Success(DemoStrings.F(
                            "表单已通过 MacAsyncRelayCommand 提交：{0}",
                            "Form submitted via MacAsyncRelayCommand: {0}",
                            finalName));
                    });
                }
            },
            canExecute: () =>
            {
                CaptureLifecycleState(out bool detachedNow);
                return !detachedNow && form.IsValid;
            },
            onException: ex =>
            {
                int eventGeneration = CaptureLifecycleState(out bool detachedNow);
                if (detachedNow)
                    return;

                MacDispatcher.Post(() =>
                {
                    if (!IsLifecycleActive(eventGeneration))
                        return;

                    resultLabel.Text = ex.Message;
                    ctx.ToastManager.Error(ex.Message);
                });
            });

        var submitButton = new MacPushButton(
            DemoStrings.T("异步提交（防重入）", "Submit Async"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Send,
            Command = submitCommand
        };

        var cancelButton = new MacPushButton(
            DemoStrings.T("取消任务", "Cancel"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.XCircle,
            IsEnabled = false
        };
        cancelButton.Clicked += () =>
        {
            CaptureLifecycleState(out bool detachedNow);
            if (detachedNow)
                return;

            submitCommand.Cancel();
            statusChip.Text = DemoStrings.T("已取消执行", "Cancelled");
            resultLabel.Text = DemoStrings.T(
                "已通过 CancellationToken 协作取消正在执行的异步提交任务。",
                "Cooperatively cancelled the in-flight async submission via CancellationToken.");
            ctx.ToastManager.Show(
                DemoStrings.T("已取消异步提交。", "Async submission cancelled."),
                MacAlertSeverity.Info,
                2.0);
        };

        var testInvalidBtn = new MacPushButton(
            DemoStrings.T("模拟错误输入", "Test Invalid"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        testInvalidBtn.Clicked += () =>
        {
            emailInput.Text = "invalid-email@";
            form.ValidateAll();
            submitCommand.NotifyCanExecuteChanged();
        };

        var restoreValidBtn = new MacPushButton(
            DemoStrings.T("恢复有效示例", "Restore Valid"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        restoreValidBtn.Clicked += () =>
        {
            nameInput.Text = DemoStrings.T("林晓明", "Alex Chen");
            emailInput.Text = "alex.chen@macui.dev";
            form.ClearValidation();
            form.ResetDirty();
            statusChip.Text = DemoStrings.T("就绪 · 校验通过", "Ready · Valid");
            submitCommand.NotifyCanExecuteChanged();
        };

        void SyncRunningVisualState(bool running, bool resetIdleStatus = false)
        {
            cancelButton.IsEnabled = running;
            runningTag.Text = running ? "IsRunning: true" : "IsRunning: false";
            runningTag.TagColor = running ? MacTagColor.Orange : MacTagColor.Neutral;
            submitButton.Text = running
                ? DemoStrings.T("提交中...", "Submitting...")
                : DemoStrings.T("异步提交（防重入）", "Submit Async");
            if (running)
            {
                statusChip.Text = DemoStrings.T("异步执行中…", "Running Async...");
            }
            else if (resetIdleStatus)
            {
                statusChip.Text = form.IsValid
                    ? DemoStrings.T("就绪 · 校验通过", "Ready · Valid")
                    : DemoStrings.F("校验未通过 ({0})", "Invalid ({0})", form.Errors.Count);
            }
        }

        submitCommand.IsRunningChanged += running =>
        {
            int eventGeneration = CaptureLifecycleState(out bool detachedNow);
            if (detachedNow)
                return;

            MacDispatcher.Post(() =>
            {
                if (!IsLifecycleActive(eventGeneration))
                    return;

                SyncRunningVisualState(running);
            });
        };

        form.ValidationChanged += result =>
        {
            CaptureLifecycleState(out bool detachedNow);
            if (detachedNow)
                return;

            submitCommand.NotifyCanExecuteChanged();
            if (!submitCommand.IsRunning)
            {
                statusChip.Text = result.IsValid
                    ? DemoStrings.T("就绪 · 校验通过", "Ready · Valid")
                    : DemoStrings.F("校验未通过 ({0})", "Invalid ({0})", form.Errors.Count);
            }
        };

        form.DirtyChanged += dirty =>
        {
            CaptureLifecycleState(out bool detachedNow);
            if (detachedNow)
                return;

            dirtyTag.Text = dirty ? DemoStrings.T("已修改 (Dirty)", "Modified (Dirty)") : DemoStrings.T("未修改", "Clean");
            dirtyTag.TagColor = dirty ? MacTagColor.Blue : MacTagColor.Neutral;
        };

        var statusStrip = new MacGrid { ColumnSpacing = 10f };
        statusStrip.Columns.Add(MacGridLength.Star(1f));
        statusStrip.Columns.Add(MacGridLength.Auto);
        statusStrip.Rows.Add(MacGridLength.Auto);
        statusStrip.Add(
            new MacWrapPanel(MacOrientation.Horizontal, 6f, 6f).AddRange(
                new MacTag("MacForm", MacTagColor.Green, icon: MacIconGlyph.CheckCircle),
                dirtyTag,
                runningTag),
            0, 0);
        statusStrip.Add(statusChip, 0, 1);

        var actionsWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(submitButton, cancelButton, testInvalidBtn, restoreValidBtn);

        var formTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(
                statusStrip,
                form,
                actionsWrap,
                resultLabel),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        var card = new MacCard(
            DemoStrings.T("V0.5 表单校验与异步命令（MacForm + MacAsyncRelayCommand）", "V0.5 Live Form Validation & Async Command"),
            DemoStrings.T(
                "集成 MacFormField 必填/邮箱正则实时校验、提交按钮自动禁用，以及 MacAsyncRelayCommand 防重入与协作取消",
                "Combines MacFormField required/email regex live validation with MacAsyncRelayCommand IsRunning re-entrancy guard & cancellation"))
        {
            Content = formTile
        };

        card.DetachedFromVisualTree += () =>
        {
            CancellationTokenSource? ctsToCancel;
            lock (lifecycleSync)
            {
                isDetached = true;
                lifecycleGeneration++;
                ctsToCancel = pageLifecycleCts;
                pageLifecycleCts = null;
            }

            if (ctsToCancel != null)
            {
                try
                {
                    ctsToCancel.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
                finally
                {
                    ctsToCancel.Dispose();
                }
            }

            submitCommand.Cancel();
        };

        card.AttachedToVisualTree += () =>
        {
            bool wasDetached;
            CancellationTokenSource? oldCts = null;
            lock (lifecycleSync)
            {
                wasDetached = isDetached;
                isDetached = false;
                if (wasDetached || pageLifecycleCts == null || pageLifecycleCts.IsCancellationRequested)
                {
                    lifecycleGeneration++;
                    oldCts = pageLifecycleCts;
                    pageLifecycleCts = new CancellationTokenSource();
                }
            }

            oldCts?.Dispose();

            if (wasDetached)
            {
                SyncRunningVisualState(submitCommand.IsRunning, resetIdleStatus: true);
                submitCommand.NotifyCanExecuteChanged();
            }
        };

        return card;
    }

    // =========================================================================
    // V0.5 Showcase Card 4: MacScreen Multi-Monitor & Advanced Window Controls
    // =========================================================================
    private static MacElement BuildV05ScreenAndWindowControlsCard(DemoContext ctx)
    {
        bool syncingWindowControls = false;

        // --- Left Tile: MacScreen.AllScreens Multi-Monitor Topology ---
        var screensListPanel = new MacStackPanel(MacOrientation.Vertical, 8f);
        var screensFooterLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void PopulateScreenList()
        {
            screensListPanel.ClearChildren();
            IReadOnlyList<MacScreenInfo> screens = MacScreen.AllScreens;
            MacScreenInfo currentWindowScreen = MacScreen.FromWindow(ctx.Root.AttachedWindow);

            for (int i = 0; i < screens.Count; i++)
            {
                MacScreenInfo screen = screens[i];
                string displayName = string.IsNullOrWhiteSpace(screen.DeviceName)
                    ? DemoStrings.F("显示器 #{0}", "Display #{0}", i + 1)
                    : screen.DeviceName;

                bool isCurrent =
                    ctx.Root.AttachedWindow != null &&
                    string.Equals(screen.DeviceName, currentWindowScreen.DeviceName, StringComparison.OrdinalIgnoreCase) &&
                    screen.Bounds == currentWindowScreen.Bounds;

                var titleRow = new MacWrapPanel(MacOrientation.Horizontal, 6f, 4f);
                titleRow.Add(new MacLabel(displayName, MacTypographyRole.Subheadline)
                {
                    FontWeight = MacFontWeight.SemiBold,
                    VerticalAlignment = MacVerticalAlignment.Center
                });

                if (screen.IsPrimary)
                    titleRow.Add(new MacTag(DemoStrings.T("主屏", "Primary"), MacTagColor.Green));
                if (isCurrent)
                    titleRow.Add(new MacTag(DemoStrings.T("当前窗口", "Current"), MacTagColor.Blue));

                string metricsText = DemoStrings.F(
                    "物理 {0}×{1} px · 逻辑 {2}×{3} DIP · {4:0.##}x DPI · {5} Hz",
                    "{0}×{1} px · {2}×{3} DIP · {4:0.##}x DPI · {5} Hz",
                    (int)Math.Round(screen.Bounds.Width),
                    (int)Math.Round(screen.Bounds.Height),
                    (int)Math.Round(screen.LogicalSize.Width),
                    (int)Math.Round(screen.LogicalSize.Height),
                    screen.DpiScale,
                    screen.RefreshRateHz);

                var rowGrid = new MacGrid { ColumnSpacing = 10f };
                rowGrid.Columns.Add(MacGridLength.Auto);
                rowGrid.Columns.Add(MacGridLength.Star(1f));
                rowGrid.Rows.Add(MacGridLength.Auto);
                rowGrid.Add(new GlyphBadgeBox(MacIconGlyph.Monitor, screen.IsPrimary), 0, 0);
                rowGrid.Add(
                    new MacStackPanel(MacOrientation.Vertical, 3f).AddRange(
                        titleRow,
                        new MacLabel(metricsText, MacTypographyRole.Caption1)
                        {
                            IsSecondary = true,
                            WordWrap = true
                        }),
                    0, 1);

                screensListPanel.Add(new ThemedSurfaceBox(rowGrid, cornerRadius: 8f, useSubtleTint: false)
                {
                    Padding = new MacThickness(10f, 8f)
                });
            }

            screensFooterLabel.Text = DemoStrings.F(
                "共检测到 {0} 台显示器（支持 Win32 Per-Monitor V2 与 Linux XRandR 实时拓扑）。",
                "Detected {0} monitor(s) via Win32 Per-Monitor V2 / Linux XRandR.",
                screens.Count);
        }

        var refreshScreensBtn = new MacPushButton(
            DemoStrings.T("刷新屏幕", "Refresh"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Refresh
        };

        var screenHeaderGrid = new MacGrid { ColumnSpacing = 8f };
        screenHeaderGrid.Columns.Add(MacGridLength.Star(1f));
        screenHeaderGrid.Columns.Add(MacGridLength.Auto);
        screenHeaderGrid.Rows.Add(MacGridLength.Auto);
        screenHeaderGrid.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(DemoStrings.T("多显示器信息", "Multi-Monitor Displays"), MacTypographyRole.Headline),
                new MacTag("MacScreen", MacTagColor.Blue, icon: MacIconGlyph.Monitor)),
            0, 0);
        screenHeaderGrid.Add(refreshScreensBtn, 0, 1);

        var screensTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                screenHeaderGrid,
                screensListPanel,
                screensFooterLabel),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Right Tile: Interactive IAdvancedWindowCapability Controls ---
        var topMostSwitch = new MacSwitch(
            ctx.Root.TopMost,
            DemoStrings.T("窗口置顶（TopMost）", "Always On Top (TopMost)"),
            ControlSize.Small);
        topMostSwitch.SnapAnimation();

        var fullscreenSwitch = new MacSwitch(
            ctx.Root.IsFullscreen,
            DemoStrings.T("无边框全屏（SetFullscreen）", "Borderless Fullscreen (SetFullscreen)"),
            ControlSize.Small);
        fullscreenSwitch.SnapAnimation();

        var canMinimizeSwitch = new MacSwitch(
            ctx.Root.CanMinimize,
            DemoStrings.T("允许最小化（CanMinimize）", "Allow Minimize"),
            ControlSize.Small);
        canMinimizeSwitch.SnapAnimation();

        var canMaximizeSwitch = new MacSwitch(
            ctx.Root.CanMaximize,
            DemoStrings.T("允许最大化（CanMaximize）", "Allow Maximize"),
            ControlSize.Small);
        canMaximizeSwitch.SnapAnimation();

        int initialOpacityPercent = MathHelper.Clamp((int)Math.Round(ctx.Root.WindowOpacity * 100f), 35, 100);
        var opacityReadout = new MacLabel(
            DemoStrings.F("窗口不透明度：{0}%", "Window Opacity: {0}%", initialOpacityPercent),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold,
            MinWidth = 128f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var opacitySlider = new MacSlider(35d, 100d, initialOpacityPercent)
        {
            ShowTicks = true,
            TickCount = 5
        };

        var windowStatusTag = new MacTag(
            DemoStrings.T("离屏模式", "Headless"),
            MacTagColor.Neutral,
            icon: MacIconGlyph.Pin);

        var windowStatusNote = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        IPlatformWindow? lastSyncedWindow = null;
        bool hasSyncedWindowState = false;

        void SyncAttachedWindowState(bool forceRefresh = false)
        {
            IPlatformWindow? attached = ctx.Root.AttachedWindow;
            bool windowChanged = !hasSyncedWindowState || !ReferenceEquals(lastSyncedWindow, attached);
            if (!windowChanged && !forceRefresh)
                return;

            lastSyncedWindow = attached;
            hasSyncedWindowState = true;

            bool hasAdvanced = attached is IAdvancedWindowCapability;
            windowStatusTag.Text = hasAdvanced
                ? DemoStrings.T("原生连接", "Live OS")
                : DemoStrings.T("离屏模式", "Headless");
            windowStatusTag.TagColor = hasAdvanced ? MacTagColor.Green : MacTagColor.Neutral;
            windowStatusNote.Text = hasAdvanced
                ? DemoStrings.T(
                    "已连接原生 IAdvancedWindowCapability，所有开关与不透明度实时作用于当前桌面窗口。",
                    "Connected to native IAdvancedWindowCapability — toggles and opacity apply live to this desktop window.")
                : DemoStrings.T(
                    "当前为离屏预览模式；在桌面窗口中运行时，所有控制将直接作用于原生 OS 窗口。",
                    "Running headless — when launched as a desktop window, all controls apply directly to the native OS window.");

            syncingWindowControls = true;
            try
            {
                topMostSwitch.IsOn = ctx.Root.TopMost;
                topMostSwitch.SnapAnimation();
                fullscreenSwitch.IsOn = ctx.Root.IsFullscreen;
                fullscreenSwitch.SnapAnimation();
                canMinimizeSwitch.IsOn = ctx.Root.CanMinimize;
                canMinimizeSwitch.SnapAnimation();
                canMaximizeSwitch.IsOn = ctx.Root.CanMaximize;
                canMaximizeSwitch.SnapAnimation();

                int opacityPercent = MathHelper.Clamp((int)Math.Round(ctx.Root.WindowOpacity * 100f), 35, 100);
                opacitySlider.Value = opacityPercent;
                opacityReadout.Text = DemoStrings.F("窗口不透明度：{0}%", "Window Opacity: {0}%", opacityPercent);
            }
            finally
            {
                syncingWindowControls = false;
            }

            PopulateScreenList();
        }

        SyncAttachedWindowState(forceRefresh: true);

        refreshScreensBtn.Clicked += () =>
        {
            SyncAttachedWindowState(forceRefresh: true);
            ctx.ToastManager.Show(
                DemoStrings.F("已刷新显示器列表：共 {0} 台。", "Refreshed displays: {0} detected.", MacScreen.AllScreens.Count),
                MacAlertSeverity.Info,
                2.0);
        };

        topMostSwitch.Toggled += isOn =>
        {
            if (syncingWindowControls)
                return;

            ctx.Root.TopMost = isOn;
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("窗口已设为置顶（Always On Top）。", "Window set to Always On Top.")
                    : DemoStrings.T("已取消窗口置顶。", "Window Always On Top disabled."),
                MacAlertSeverity.Info,
                2.0);
        };

        fullscreenSwitch.Toggled += isOn =>
        {
            if (syncingWindowControls)
                return;

            ctx.Root.SetFullscreen(isOn);
            ctx.ToastManager.Show(
                ctx.Root.AttachedWindow is IAdvancedWindowCapability
                    ? (isOn
                        ? DemoStrings.T("已切换至无边框显示器全屏模式。", "Entered borderless monitor fullscreen.")
                        : DemoStrings.T("已退出全屏并恢复窗口尺寸。", "Exited borderless fullscreen."))
                    : DemoStrings.T("全屏切换仅在桌面窗口模式下生效。", "Fullscreen requires an interactive desktop window."),
                MacAlertSeverity.Info,
                2.2);
        };

        canMinimizeSwitch.Toggled += isOn =>
        {
            if (syncingWindowControls)
                return;

            ctx.Root.CanMinimize = isOn;
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("已启用窗口最小化按钮。", "Window minimize enabled.")
                    : DemoStrings.T("已禁用窗口最小化按钮。", "Window minimize disabled."),
                MacAlertSeverity.Info,
                1.8);
        };

        canMaximizeSwitch.Toggled += isOn =>
        {
            if (syncingWindowControls)
                return;

            ctx.Root.CanMaximize = isOn;
            ctx.ToastManager.Show(
                isOn
                    ? DemoStrings.T("已启用窗口最大化按钮。", "Window maximize enabled.")
                    : DemoStrings.T("已禁用窗口最大化按钮。", "Window maximize disabled."),
                MacAlertSeverity.Info,
                1.8);
        };

        opacitySlider.ValueChanged += val =>
        {
            int pct = MathHelper.Clamp((int)Math.Round(val), 35, 100);
            opacityReadout.Text = DemoStrings.F("窗口不透明度：{0}%", "Window Opacity: {0}%", pct);
            if (syncingWindowControls)
                return;

            ctx.Root.WindowOpacity = pct / 100f;
        };

        var resetWindowBtn = new MacPushButton(
            DemoStrings.T("恢复默认窗口状态", "Reset Window State"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Refresh
        };
        resetWindowBtn.Clicked += () =>
        {
            syncingWindowControls = true;
            try
            {
                ctx.Root.TopMost = false;
                if (ctx.Root.IsFullscreen)
                    ctx.Root.SetFullscreen(false);
                ctx.Root.CanMinimize = true;
                ctx.Root.CanMaximize = true;
                ctx.Root.WindowOpacity = 1f;

                topMostSwitch.IsOn = false;
                fullscreenSwitch.IsOn = false;
                canMinimizeSwitch.IsOn = true;
                canMaximizeSwitch.IsOn = true;
                opacitySlider.Value = 100d;
                opacityReadout.Text = DemoStrings.F("窗口不透明度：{0}%", "Window Opacity: {0}%", 100);
            }
            finally
            {
                syncingWindowControls = false;
            }

            ctx.ToastManager.Success(DemoStrings.T("已恢复默认窗口置顶、全屏与 100% 不透明度。", "Restored default window TopMost, fullscreen, and 100% opacity."));
        };

        var opacityRowGrid = new MacGrid { ColumnSpacing = 10f };
        opacityRowGrid.Columns.Add(MacGridLength.Auto);
        opacityRowGrid.Columns.Add(MacGridLength.Star(1f));
        opacityRowGrid.Rows.Add(MacGridLength.Auto);
        opacityRowGrid.Add(opacityReadout, 0, 0);
        opacityRowGrid.Add(opacitySlider, 0, 1);

        var windowControlsTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("高级窗口控制", "Advanced Window Controls"), MacTypographyRole.Headline),
                    windowStatusTag),
                topMostSwitch,
                fullscreenSwitch,
                new MacWrapPanel(MacOrientation.Horizontal, 14f, 6f).AddRange(canMinimizeSwitch, canMaximizeSwitch),
                opacityRowGrid,
                new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f).AddRange(resetWindowBtn),
                windowStatusNote),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        var card = new AttachedWindowAwareCard(
            DemoStrings.T("V0.5 多显示器拓扑与高级窗口控制", "V0.5 Multi-Monitor & Advanced Window Controls"),
            DemoStrings.T(
                "实时展示 MacScreen.AllScreens 物理/逻辑分辨率、DPI 缩放与刷新率，并提供 TopMost、无边框全屏与窗口透明度实时控制",
                "Inspect live MacScreen.AllScreens resolution, DPI scale, and refresh Hz, plus interactive TopMost, SetFullscreen, and WindowOpacity controls"),
            () => SyncAttachedWindowState(forceRefresh: false))
        {
            Content = DemoChrome.CreateTwoColumnGrid(screensTile, windowControlsTile, 14f)
        };

        card.AttachedToVisualTree += () => SyncAttachedWindowState(forceRefresh: ctx.Root.AttachedWindow != null);

        WindowRefreshSlots.GetValue(ctx.Root, _ => new AttachedWindowRefreshSlot()).Refresh =
            () => SyncAttachedWindowState(forceRefresh: true);

        return card;
    }

    // =========================================================================
    // Section -1: V0.3 Transition Animation Studio (Interactive Lab)
    // =========================================================================
    private static MacElement BuildTransitionAnimationStudioCard(DemoContext ctx)
    {
        bool syncingStudio = false;

        // --- 4 Vivid macOS Showcase Cards for the Live Transition Preview Stage ---
        MacElement[] stageCards =
        {
            BuildShowcaseStageSlide(
                stepBadge: "01",
                title: DemoStrings.T("经典 Sequoia 磨砂", "Classic Sequoia Frosted"),
                description: DemoStrings.T(
                    "经典 macOS Sequoia 分层磨砂质感、像素级清晰边界与标准桌面控件密度。",
                    "Authentic macOS Sequoia frosted surface hierarchy, crisp hairlines, and balanced desktop density."),
                chipA: DemoStrings.T("macOS Sequoia", "macOS Sequoia"),
                chipB: DemoStrings.T("像素对齐 · 2x 高清", "Pixel-Snapped · 2x"),
                presetIconName: nameof(MacSvgPresets.Layers),
                gradStart: MacColor.FromHex("#172554"),
                gradMid: MacColor.FromHex("#2563EB"),
                gradEnd: MacColor.FromHex("#06B6D4"),
                orbColor: MacColor.FromHex("#38BDF8")),

            BuildShowcaseStageSlide(
                stepBadge: "02",
                title: DemoStrings.T("macOS 26 液态玻璃", "macOS 26 Liquid Glass"),
                description: DemoStrings.T(
                    "高光折射玻璃边框、自适应毛玻璃胶囊按钮与柔和通透的沉浸层次。",
                    "Specular glass rim refraction, translucent pill capsules, and adaptive frosted vibrancy."),
                chipA: DemoStrings.T("Tahoe 液态玻璃", "Tahoe Liquid Glass"),
                chipB: DemoStrings.T("动态折射高光", "Specular Rim"),
                presetIconName: nameof(MacSvgPresets.Sparkles),
                gradStart: MacColor.FromHex("#3B0764"),
                gradMid: MacColor.FromHex("#9333EA"),
                gradEnd: MacColor.FromHex("#EC4899"),
                orbColor: MacColor.FromHex("#F472B6")),

            BuildShowcaseStageSlide(
                stepBadge: "03",
                title: DemoStrings.T("OKLCH 动态色彩", "OKLCH Dynamic Color"),
                description: DemoStrings.T(
                    "感知均匀的 OKLCH 色彩体系，8 套苹果强调色与浅色/深色平滑淡入联动。",
                    "Perceptually uniform OKLCH color tokens driving 8 Apple accents and smooth Light/Dark fades."),
                chipA: DemoStrings.T("8 套系统强调色", "8 Apple Accents"),
                chipB: DemoStrings.T("主题平滑过渡", "Smooth Theme Veil"),
                presetIconName: nameof(MacSvgPresets.Palette),
                gradStart: MacColor.FromHex("#064E3B"),
                gradMid: MacColor.FromHex("#059669"),
                gradEnd: MacColor.FromHex("#F59E0B"),
                orbColor: MacColor.FromHex("#34D399")),

            BuildShowcaseStageSlide(
                stepBadge: "04",
                title: DemoStrings.T("Skia 120fps 引擎", "Skia 120fps Engine"),
                description: DemoStrings.T(
                    "硬件加速 SaveLayer 合成、弹簧物理缓动曲线，并自动尊重减弱动态无障碍设置。",
                    "Hardware-accelerated SaveLayer compositing, spring easing curves, and Reduce Motion awareness."),
                chipA: DemoStrings.T("GPU 离屏合成", "GPU SaveLayer"),
                chipB: DemoStrings.T("苹果弹簧曲线", "Apple Spring Curves"),
                presetIconName: nameof(MacSvgPresets.Bolt),
                gradStart: MacColor.FromHex("#0F172A"),
                gradMid: MacColor.FromHex("#1E3A5F"),
                gradEnd: MacColor.FromHex("#0EA5E9"),
                orbColor: MacColor.FromHex("#22D3EE"))
        };

        int stageIndex = 0;
        var previewStage = new MacTransitionContentControl(stageCards[0])
        {
            FollowGlobalConfig = true,
            Height = 192f,
            TransitionDistance = 46f
        };

        string FormatActiveReadout(MacPageTransitionKind kind, double durationSeconds, bool reduceMotion)
        {
            int ms = MathHelper.Clamp((int)Math.Round(durationSeconds * 1000.0), 60, 1500);
            string modeName = ShowcaseWindowFactory.GetTransitionDisplayName(kind, compact: true);
            if (reduceMotion)
            {
                return DemoStrings.F(
                    "{0} · {1} ms · 减弱动态",
                    "{0} · {1} ms · Reduce Motion",
                    modeName,
                    ms);
            }

            return DemoStrings.F(
                "{0} · {1} ms",
                "{0} · {1} ms",
                modeName,
                ms);
        }

        var modeStatusChip = new MacTag(
            FormatActiveReadout(MacConfig.DefaultPageTransition, MacConfig.PageTransitionDurationSeconds, MacConfig.ReduceMotion),
            MacTagColor.Blue,
            icon: MacIconGlyph.Sparkles);

        var slideCounterChip = new DemoChrome.StatusChip("1 / 4", highlight: false);

        // --- Row 1: 8-Mode One-Click Transition Picker ---
        var pickerHeaderRow = new MacGrid { ColumnSpacing = 10f };
        pickerHeaderRow.Columns.Add(MacGridLength.Star(1f));
        pickerHeaderRow.Columns.Add(MacGridLength.Auto);
        pickerHeaderRow.Rows.Add(MacGridLength.Auto);

        pickerHeaderRow.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(DemoStrings.T("8 种页面切换过渡模式（一键应用并实时预览）", "8 Page Transition Modes (One-Click Apply & Live Preview)"), MacTypographyRole.Headline),
                new MacTag("V0.3", MacTagColor.Purple, icon: MacIconGlyph.Sparkles)),
            0, 0);
        pickerHeaderRow.Add(modeStatusChip, 0, 1);

        var modeButtons = new List<(MacPageTransitionKind Kind, MacPushButton Button)>(ShowcaseWindowFactory.AllPageTransitions.Count);
        var modePillWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);

        void RefreshModeButtonStyles(MacPageTransitionKind activeKind)
        {
            for (int i = 0; i < modeButtons.Count; i++)
            {
                bool isActive = modeButtons[i].Kind == activeKind;
                modeButtons[i].Button.Variant = isActive ? MacButtonVariant.Primary : MacButtonVariant.Secondary;
            }
        }

        void StepPreviewStage(int delta, MacPageTransitionKind? explicitKind = null)
        {
            stageIndex = (stageIndex + delta + stageCards.Length) % stageCards.Length;
            MacTransitionDirection direction = delta >= 0
                ? MacTransitionDirection.Forward
                : MacTransitionDirection.Backward;
            slideCounterChip.Text = $"{stageIndex + 1} / {stageCards.Length}";
            previewStage.TransitionTo(
                stageCards[stageIndex],
                direction,
                overrideTransition: explicitKind,
                overrideDurationSeconds: MacConfig.PageTransitionDurationSeconds);
        }

        for (int i = 0; i < ShowcaseWindowFactory.AllPageTransitions.Count; i++)
        {
            MacPageTransitionKind kind = ShowcaseWindowFactory.AllPageTransitions[i];
            bool isSelected = kind == MacConfig.DefaultPageTransition;
            var pillBtn = new MacPushButton(
                ShowcaseWindowFactory.GetTransitionDisplayName(kind, compact: true),
                isSelected ? MacButtonVariant.Primary : MacButtonVariant.Secondary,
                ControlSize.Small);

            pillBtn.Clicked += () =>
            {
                MacConfig.SetPageTransition(kind);
                RefreshModeButtonStyles(kind);
                modeStatusChip.Text = FormatActiveReadout(kind, MacConfig.PageTransitionDurationSeconds, MacConfig.ReduceMotion);
                StepPreviewStage(+1, explicitKind: kind);
            };

            modeButtons.Add((kind, pillBtn));
            modePillWrap.Add(pillBtn);
        }

        // --- Row 2: Live Stage Frame + Transport & Duration Controls ---
        var prevStageBtn = new MacPushButton(
            DemoStrings.T("← 上一页", "← Prev"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        prevStageBtn.Clicked += () => StepPreviewStage(-1);

        var nextStageBtn = new MacPushButton(
            DemoStrings.T("下一页 →", "Next →"),
            MacButtonVariant.Primary,
            ControlSize.Small);
        nextStageBtn.Clicked += () => StepPreviewStage(+1);

        var transportGroup = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(prevStageBtn, slideCounterChip, nextStageBtn);

        int initialDurationMs = MathHelper.Clamp((int)Math.Round(MacConfig.PageTransitionDurationSeconds * 1000.0), 120, 650);
        var stageDurationLabel = new MacLabel(
            DemoStrings.F("过渡时长：{0} ms", "Duration: {0} ms", initialDurationMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold,
            MinWidth = 112f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var stageDurationSlider = new MacSlider(120d, 650d, initialDurationMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        stageDurationSlider.ValueChanged += v =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(v), 120, 650);
            stageDurationLabel.Text = DemoStrings.F("过渡时长：{0} ms", "Duration: {0} ms", ms);
            modeStatusChip.Text = FormatActiveReadout(MacConfig.DefaultPageTransition, ms / 1000.0, MacConfig.ReduceMotion);
            if (syncingStudio)
                return;

            MacConfig.SetPageTransition(MacConfig.DefaultPageTransition, ms / 1000.0);
        };

        var durationControlGrid = new MacGrid { ColumnSpacing = 10f };
        durationControlGrid.Columns.Add(MacGridLength.Auto);
        durationControlGrid.Columns.Add(MacGridLength.Star(1f));
        durationControlGrid.Rows.Add(MacGridLength.Auto);
        durationControlGrid.Add(stageDurationLabel, 0, 0);
        durationControlGrid.Add(stageDurationSlider, 0, 1);

        var transportStripGrid = new MacGrid { ColumnSpacing = 18f };
        transportStripGrid.Columns.Add(MacGridLength.Auto);
        transportStripGrid.Columns.Add(MacGridLength.Star(1f));
        transportStripGrid.Rows.Add(MacGridLength.Auto);
        transportStripGrid.Add(transportGroup, 0, 0);
        transportStripGrid.Add(durationControlGrid, 0, 1);

        var stageFrame = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                previewStage,
                transportStripGrid),
            cornerRadius: 12f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(12f, 12f)
        };

        // --- Row 3: Other Transition Previews (Modal Pop / Sheet Slide / Theme Fade) + Mini 3-Tab MacTabView ---
        var modalPopBtn = new MacPushButton(
            DemoStrings.T("弹窗微缩放预览", "Modal Pop"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        modalPopBtn.Clicked += () =>
        {
            bool shown = MacModal.Confirm(
                title: DemoStrings.T("弹窗微缩放动画预览", "Modal Spring-Pop Preview"),
                message: DemoStrings.T(
                    "弹窗打开时以苹果弹簧微缩放（0.94 → 1.0）平滑弹入，关闭时柔和淡出。",
                    "Modals enter with a crisp 0.94 → 1.0 Apple spring-pop and fade out cleanly on dismiss."),
                onConfirm: () => ctx.ToastManager.Success(
                    DemoStrings.T("已确认弹窗微缩放过渡预览。", "Modal spring-pop preview confirmed.")),
                confirmText: DemoStrings.T("知道了", "Got It"),
                cancelText: DemoStrings.T("关闭", "Close"));

            if (!shown)
                ctx.ShowDemoAlert();
        };

        var sheetSlideBtn = new MacPushButton(
            DemoStrings.T("顶部 Sheet 滑出", "Sheet Slide"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Layers
        };
        sheetSlideBtn.Clicked += () =>
        {
            var sheetPreviewBody = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacLabel(
                    DemoStrings.T(
                        "顶部附加 Sheet 采用 macOS 原生下滑入场与上滑收起曲线，并在关闭后自动清理叠加层。",
                        "Top-attached sheets glide down smoothly on entry and slide back up cleanly when dismissed."),
                    MacTypographyRole.Body)
                {
                    IsSecondary = true,
                    WordWrap = true
                },
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacTag(DemoStrings.T("顶部下滑进入", "Slide Down Enter"), MacTagColor.Blue),
                    new MacTag(DemoStrings.T("上滑柔和收起", "Slide Up Exit"), MacTagColor.Purple)));

            bool shown = MacModal.ShowSheet(
                title: DemoStrings.T("顶部 Sheet 滑出动画", "Sheet Slide Transition"),
                content: sheetPreviewBody,
                subtitle: DemoStrings.T("支持键盘 Esc 与点击按钮平滑收起", "Press Esc or click a button to dismiss smoothly"),
                onConfirm: () => ctx.ToastManager.Success(
                    DemoStrings.T("已完成顶部 Sheet 滑出过渡演示。", "Sheet slide transition previewed.")),
                confirmText: DemoStrings.T("完成", "Done"),
                cancelText: DemoStrings.T("取消", "Cancel"));

            if (!shown)
                ctx.ShowDemoSheet();
        };

        var themeFadeBtn = new MacPushButton(
            DemoStrings.T("切换浅色/深色过渡", "Theme Fade"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Moon
        };
        themeFadeBtn.Clicked += () =>
        {
            MacThemeMode before = ctx.Root.Theme.Mode;
            MacConfig.ToggleDarkMode();
            if (ctx.Root.Theme.Mode == before)
                ctx.Root.Theme = ctx.Root.Theme.WithMode(before == MacThemeMode.Dark ? MacThemeMode.Light : MacThemeMode.Dark);
        };

        var reduceMotionInlineSwitch = new MacSwitch(
            MacConfig.ReduceMotion,
            DemoStrings.T("减弱动态效果（无障碍即时切换）", "Reduce Motion (instant transitions)"),
            ControlSize.Small);
        reduceMotionInlineSwitch.SnapAnimation();
        reduceMotionInlineSwitch.Toggled += isOn =>
        {
            if (syncingStudio)
                return;

            MacConfig.ReduceMotion = isOn;
        };

        var overlaysTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("弹窗、Sheet 与主题过渡", "Modal, Sheet & Theme Transitions"), MacTypographyRole.Headline),
                    new MacTag(DemoStrings.T("实时触发", "Interactive"), MacTagColor.Green)),
                new MacLabel(
                    DemoStrings.T(
                        "一站式体验对话框微缩放弹入、顶部 Sheet 滑出收起，以及浅色/深色切换时的平滑遮罩淡出。",
                        "Test modal spring-pop entrance, top Sheet slide-down/up choreography, and smooth Light/Dark theme veil fades."),
                    MacTypographyRole.Caption1)
                {
                    IsSecondary = true,
                    WordWrap = true
                },
                new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f).AddRange(modalPopBtn, sheetSlideBtn, themeFadeBtn),
                reduceMotionInlineSwitch),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Right Tile: Mini 3-Tab MacTabView with SlideHorizontal ---
        MacElement BuildMiniTabPane(string badgeText, MacTagColor badgeColor, string heading, string body) =>
            new ThemedSurfaceBox(
                new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
                    new MacStackPanel(MacOrientation.Horizontal, 8f)
                    {
                        VerticalChildAlignment = MacVerticalAlignment.Center
                    }.AddRange(
                        new MacLabel(heading, MacTypographyRole.Subheadline) { FontWeight = MacFontWeight.SemiBold },
                        new MacTag(badgeText, badgeColor)),
                    new MacLabel(body, MacTypographyRole.Caption1)
                    {
                        IsSecondary = true,
                        WordWrap = true
                    }),
                cornerRadius: 9f,
                useSubtleTint: false)
            {
                Padding = new MacThickness(12f, 10f)
            };

        var miniTabView = new MacTabView
        {
            ContentTransition = MacPageTransitionKind.SlideHorizontal,
            TransitionDurationSeconds = 0.24,
            CenterHeader = false,
            HeaderSpacing = 10f
        };
        miniTabView
            .AddTab(
                "tab-slide",
                DemoStrings.T("方向滑动", "Slide"),
                BuildMiniTabPane(
                    DemoStrings.T("左右感知", "Directional"),
                    MacTagColor.Blue,
                    DemoStrings.T("分段滑块与内容同步左右滑动", "Synchronized Pill + Horizontal Content Slide"),
                    DemoStrings.T(
                        "点击右侧标签内容向左推进，返回左侧标签自动反向滑回，与苹果分段控制器弹簧滑块保持一致节奏。",
                        "Advancing right slides forward while stepping back reverses direction, perfectly matching the segmented spring pill.")))
            .AddTab(
                "tab-spring",
                DemoStrings.T("弹簧曲线", "Spring"),
                BuildMiniTabPane(
                    DemoStrings.T("弹性回弹", "EaseOutBack"),
                    MacTagColor.Purple,
                    DemoStrings.T("零卡顿 120fps 缓动与快速连点安全", "120fps Easing & Rapid-Click Safe"),
                    DemoStrings.T(
                        "在动画尚未结束时连续切换标签或侧栏页面，旧页面立即安全卸载，绝不产生重叠残影。",
                        "Rapidly switching tabs or sidebar pages mid-flight cleanly disposes the prior exiting view with zero overlap.")))
            .AddTab(
                "tab-a11y",
                DemoStrings.T("无障碍", "A11y"),
                BuildMiniTabPane(
                    DemoStrings.T("减弱动态", "ReduceMotion"),
                    MacTagColor.Green,
                    DemoStrings.T("自动遵循全局减弱动态与导出快照对齐", "Respects Reduce Motion & Snapshot Safety"),
                    DemoStrings.T(
                        "开启减弱动态或导出离屏 2x 截图时自动瞬间定帧，保障阅读舒适度与截图零半透明残帧。",
                        "Snaps instantaneously when Reduce Motion is active or during headless 2x PNG snapshot exports.")));
        miniTabView.SnapAnimation();

        var tabTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("标签页滑动联动", "Tab View Slide Sync"), MacTypographyRole.Headline),
                    new MacTag(DemoStrings.T("水平滑动", "SlideHorizontal"), MacTagColor.Purple)),
                miniTabView),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Sync Studio Controls with Settings Drawer / Overview / Global MacConfig ---
        ShowcaseWindowFactory.RegisterTransitionSync(ctx, (kind, durationSeconds) =>
        {
            if (syncingStudio)
                return;

            syncingStudio = true;
            try
            {
                RefreshModeButtonStyles(kind);
                int ms = MathHelper.Clamp((int)Math.Round(durationSeconds * 1000.0), 120, 650);
                stageDurationSlider.Value = ms;
                stageDurationLabel.Text = DemoStrings.F("过渡时长：{0} ms", "Duration: {0} ms", ms);
                modeStatusChip.Text = FormatActiveReadout(kind, durationSeconds, MacConfig.ReduceMotion);
            }
            finally
            {
                syncingStudio = false;
            }
        });

        ShowcaseWindowFactory.RegisterReduceMotionSync(ctx, reduceMotion =>
        {
            if (syncingStudio)
                return;

            syncingStudio = true;
            try
            {
                reduceMotionInlineSwitch.IsOn = reduceMotion;
                modeStatusChip.Text = FormatActiveReadout(
                    MacConfig.DefaultPageTransition,
                    MacConfig.PageTransitionDurationSeconds,
                    reduceMotion);
            }
            finally
            {
                syncingStudio = false;
            }
        });

        var studioBody = new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(
            pickerHeaderRow,
            modePillWrap,
            stageFrame,
            DemoChrome.CreateTwoColumnGrid(overlaysTile, tabTile, 14f));

        return new MacCard(
            DemoStrings.T("过渡动画预览实验室", "Transition Animation Studio"),
            DemoStrings.T(
                "一键切换全部 8 种页面过渡动效并即时同步至左侧 14 个页面，同时预览弹窗、Sheet、主题淡入与标签滑动",
                "Test all 8 page transitions live (synced to all 14 sidebar pages), plus modal pop, Sheet slide, theme fade & tab transitions"))
        {
            Content = studioBody
        };
    }

    // =========================================================================
    // Section -0.5: Window Minimize (6 Modes) & Fullscreen/Maximize (6 Modes)
    // =========================================================================
    private static MacElement BuildWindowMinimizeAndMaximizeCard(DemoContext ctx)
    {
        bool syncingWindowTransitions = false;

        // --- Part 1: 6 Minimize Effects ---
        static string FormatMinimizeStatus(MacWindowMinimizeEffect effect, int durationMs) =>
            DemoStrings.F(
                "{0} · {1} ms",
                "{0} · {1} ms",
                ShowcaseWindowFactory.GetMinimizeEffectDisplayName(effect, compact: true),
                MathHelper.Clamp(durationMs, 120, 800));

        var minimizeStatusTag = new MacTag(
            FormatMinimizeStatus(MacConfig.MinimizeEffect, MacConfig.MinimizeDurationMs),
            MacTagColor.Purple,
            icon: MacIconGlyph.Sparkles);

        var minimizeHeaderGrid = new MacGrid { ColumnSpacing = 10f };
        minimizeHeaderGrid.Columns.Add(MacGridLength.Star(1f));
        minimizeHeaderGrid.Columns.Add(MacGridLength.Auto);
        minimizeHeaderGrid.Rows.Add(MacGridLength.Auto);
        minimizeHeaderGrid.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(DemoStrings.T("最小化动画选择器（6 种一键切换）", "Minimize Effect Selector (6 Modes)"), MacTypographyRole.Headline),
                new MacTag(DemoStrings.T("最小化 / 还原", "Minimize / Restore"), MacTagColor.Purple)),
            0, 0);
        minimizeHeaderGrid.Add(minimizeStatusTag, 0, 1);

        var minimizeButtons = new List<(MacWindowMinimizeEffect Effect, MacPushButton Button)>(ShowcaseWindowFactory.AllMinimizeEffects.Count);
        var minimizePillWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);

        void RefreshMinimizePillStyles(MacWindowMinimizeEffect active)
        {
            for (int i = 0; i < minimizeButtons.Count; i++)
            {
                bool isActive = minimizeButtons[i].Effect == active;
                minimizeButtons[i].Button.Variant = isActive ? MacButtonVariant.Primary : MacButtonVariant.Secondary;
            }
        }

        for (int i = 0; i < ShowcaseWindowFactory.AllMinimizeEffects.Count; i++)
        {
            MacWindowMinimizeEffect effect = ShowcaseWindowFactory.AllMinimizeEffects[i];
            bool isSelected = effect == MacConfig.MinimizeEffect;
            var pillBtn = new MacPushButton(
                ShowcaseWindowFactory.GetMinimizeEffectDisplayName(effect),
                isSelected ? MacButtonVariant.Primary : MacButtonVariant.Secondary,
                ControlSize.Small);

            pillBtn.Clicked += () =>
            {
                MacConfig.SetMinimizeEffect(effect);
                RefreshMinimizePillStyles(effect);
                minimizeStatusTag.Text = FormatMinimizeStatus(effect, MacConfig.MinimizeDurationMs);
                ctx.ToastManager.Show(
                    DemoStrings.F("窗口最小化动画已切换为：{0}", "Window minimize effect set to: {0}", ShowcaseWindowFactory.GetMinimizeEffectDisplayName(effect)),
                    MacAlertSeverity.Info,
                    2.2);
            };

            minimizeButtons.Add((effect, pillBtn));
            minimizePillWrap.Add(pillBtn);
        }

        int initialMinMs = MathHelper.Clamp(MacConfig.MinimizeDurationMs, 120, 800);
        var minimizeDurationReadout = new MacLabel(
            DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", initialMinMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold,
            MinWidth = 112f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var minimizeDurationSlider = new MacSlider(120d, 800d, initialMinMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        minimizeDurationSlider.ValueChanged += v =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(v), 120, 800);
            minimizeDurationReadout.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
            minimizeStatusTag.Text = FormatMinimizeStatus(MacConfig.MinimizeEffect, ms);
            if (syncingWindowTransitions)
                return;

            MacConfig.SetMinimizeEffect(MacConfig.MinimizeEffect, ms);
        };

        var previewMinBtn = new MacPushButton(
            DemoStrings.T("预览最小化效果", "Preview Minimize"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewMinBtn.Clicked += () => ShowcaseWindowFactory.PlayMinimizeEffectPreview(ctx);

        var minimizeControlRow = new MacGrid { ColumnSpacing = 12f };
        minimizeControlRow.Columns.Add(MacGridLength.Auto);
        minimizeControlRow.Columns.Add(MacGridLength.Star(1f));
        minimizeControlRow.Columns.Add(MacGridLength.Auto);
        minimizeControlRow.Rows.Add(MacGridLength.Auto);
        minimizeControlRow.Add(minimizeDurationReadout, 0, 0);
        minimizeControlRow.Add(minimizeDurationSlider, 0, 1);
        minimizeControlRow.Add(previewMinBtn, 0, 2);

        var minimizeBox = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                minimizeHeaderGrid,
                minimizePillWrap,
                minimizeControlRow),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Part 2: 6 Fullscreen / Maximize Effects ---
        static string FormatMaximizeStatus(MacWindowMaximizeEffect effect, int durationMs) =>
            DemoStrings.F(
                "{0} · {1} ms",
                "{0} · {1} ms",
                ShowcaseWindowFactory.GetMaximizeEffectDisplayName(effect, compact: true),
                MathHelper.Clamp(durationMs, 120, 650));

        var maximizeStatusTag = new MacTag(
            FormatMaximizeStatus(MacConfig.MaximizeEffect, MacConfig.MaximizeDurationMs),
            MacTagColor.Green,
            icon: MacIconGlyph.Sparkles);

        var maximizeHeaderGrid = new MacGrid { ColumnSpacing = 10f };
        maximizeHeaderGrid.Columns.Add(MacGridLength.Star(1f));
        maximizeHeaderGrid.Columns.Add(MacGridLength.Auto);
        maximizeHeaderGrid.Rows.Add(MacGridLength.Auto);
        maximizeHeaderGrid.Add(
            new MacStackPanel(MacOrientation.Horizontal, 8f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(
                new MacLabel(DemoStrings.T("全屏 / 最大化动画选择器（6 种一键切换）", "Fullscreen & Maximize Selector (6 Modes)"), MacTypographyRole.Headline),
                new MacTag(DemoStrings.T("双帧丝滑形变", "Dual-Snapshot"), MacTagColor.Green)),
            0, 0);
        maximizeHeaderGrid.Add(maximizeStatusTag, 0, 1);

        var maximizeButtons = new List<(MacWindowMaximizeEffect Effect, MacPushButton Button)>(ShowcaseWindowFactory.AllMaximizeEffects.Count);
        var maximizePillWrap = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f);

        void RefreshMaximizePillStyles(MacWindowMaximizeEffect active)
        {
            for (int i = 0; i < maximizeButtons.Count; i++)
            {
                bool isActive = maximizeButtons[i].Effect == active;
                maximizeButtons[i].Button.Variant = isActive ? MacButtonVariant.Primary : MacButtonVariant.Secondary;
            }
        }

        for (int i = 0; i < ShowcaseWindowFactory.AllMaximizeEffects.Count; i++)
        {
            MacWindowMaximizeEffect effect = ShowcaseWindowFactory.AllMaximizeEffects[i];
            bool isSelected = effect == MacConfig.MaximizeEffect;
            var pillBtn = new MacPushButton(
                ShowcaseWindowFactory.GetMaximizeEffectDisplayName(effect),
                isSelected ? MacButtonVariant.Primary : MacButtonVariant.Secondary,
                ControlSize.Small);

            pillBtn.Clicked += () =>
            {
                MacConfig.SetMaximizeEffect(effect);
                RefreshMaximizePillStyles(effect);
                maximizeStatusTag.Text = FormatMaximizeStatus(effect, MacConfig.MaximizeDurationMs);
                ctx.ToastManager.Show(
                    DemoStrings.F("全屏 / 最大化动画已切换为：{0}", "Fullscreen/maximize effect set to: {0}", ShowcaseWindowFactory.GetMaximizeEffectDisplayName(effect)),
                    MacAlertSeverity.Info,
                    2.2);
            };

            maximizeButtons.Add((effect, pillBtn));
            maximizePillWrap.Add(pillBtn);
        }

        int initialMaxMs = MathHelper.Clamp(MacConfig.MaximizeDurationMs, 120, 650);
        var maximizeDurationReadout = new MacLabel(
            DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", initialMaxMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold,
            MinWidth = 112f,
            VerticalAlignment = MacVerticalAlignment.Center
        };

        var maximizeDurationSlider = new MacSlider(120d, 650d, initialMaxMs)
        {
            ShowTicks = true,
            TickCount = 5
        };
        maximizeDurationSlider.ValueChanged += v =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(v), 120, 650);
            maximizeDurationReadout.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
            maximizeStatusTag.Text = FormatMaximizeStatus(MacConfig.MaximizeEffect, ms);
            if (syncingWindowTransitions)
                return;

            MacConfig.SetMaximizeEffect(MacConfig.MaximizeEffect, ms);
        };

        var previewMaxBtn = new MacPushButton(
            DemoStrings.T("预览全屏动画", "Preview Maximize"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewMaxBtn.Clicked += () => ShowcaseWindowFactory.PlayMaximizeEffectPreview(ctx);

        var toggleMaxBtn = new MacPushButton(
            DemoStrings.T("直接切换全屏", "Toggle Maximize"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Layers
        };
        toggleMaxBtn.Clicked += () => ShowcaseWindowFactory.ToggleWindowMaximize(ctx);

        var maximizeActionStack = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(previewMaxBtn, toggleMaxBtn);

        var maximizeControlRow = new MacGrid { ColumnSpacing = 12f };
        maximizeControlRow.Columns.Add(MacGridLength.Auto);
        maximizeControlRow.Columns.Add(MacGridLength.Star(1f));
        maximizeControlRow.Columns.Add(MacGridLength.Auto);
        maximizeControlRow.Rows.Add(MacGridLength.Auto);
        maximizeControlRow.Add(maximizeDurationReadout, 0, 0);
        maximizeControlRow.Add(maximizeDurationSlider, 0, 1);
        maximizeControlRow.Add(maximizeActionStack, 0, 2);

        var maximizeBox = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                maximizeHeaderGrid,
                maximizePillWrap,
                maximizeControlRow),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Live bidirectional sync with Settings Drawer, OverviewPage & MacConfig ---
        ShowcaseWindowFactory.RegisterMinimizeEffectSync(ctx, (effect, durationMs) =>
        {
            if (syncingWindowTransitions)
                return;

            syncingWindowTransitions = true;
            try
            {
                RefreshMinimizePillStyles(effect);
                int ms = MathHelper.Clamp(durationMs, 120, 800);
                minimizeDurationSlider.Value = ms;
                minimizeDurationReadout.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
                minimizeStatusTag.Text = FormatMinimizeStatus(effect, ms);
            }
            finally
            {
                syncingWindowTransitions = false;
            }
        });

        ShowcaseWindowFactory.RegisterMaximizeEffectSync(ctx, (effect, durationMs) =>
        {
            if (syncingWindowTransitions)
                return;

            syncingWindowTransitions = true;
            try
            {
                RefreshMaximizePillStyles(effect);
                int ms = MathHelper.Clamp(durationMs, 120, 650);
                maximizeDurationSlider.Value = ms;
                maximizeDurationReadout.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
                maximizeStatusTag.Text = FormatMaximizeStatus(effect, ms);
            }
            finally
            {
                syncingWindowTransitions = false;
            }
        });

        var body = new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(minimizeBox, maximizeBox);

        return new MacCard(
            DemoStrings.T("窗口最小化与全屏/最大化动画", "Window Minimize & Maximize Transitions"),
            DemoStrings.T(
                "一键切换全部 6 种最小化动效与 6 种全屏/最大化双帧形变动效，实时同步至当前窗口与右侧设置抽屉",
                "One-click selector for all 6 minimize effects and 6 dual-snapshot fullscreen/maximize transitions, live-synced with the window and Settings Drawer"))
        {
            Content = body
        };
    }

    private static MacElement BuildShowcaseStageSlide(
        string stepBadge,
        string title,
        string description,
        string chipA,
        string chipB,
        string presetIconName,
        MacColor gradStart,
        MacColor gradMid,
        MacColor gradEnd,
        MacColor orbColor)
    {
        var iconTile = new MacBorder(
            new MacSvgIcon(presetIconName, 30f)
            {
                UseStrokeMode = true,
                StrokeWidth = 1.9f,
                StrokeColor = MacColor.White
            })
        {
            Width = 62f,
            Height = 62f,
            Padding = new MacThickness(15f),
            CornerRadius = new MacCornerRadius(16f),
            UseSquircle = true,
            BorderThickness = 1f,
            BorderColor = MacColor.FromRgba(255, 255, 255, 0.34),
            Background = new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.16))
        };

        var iconSlot = new MacStackPanel(MacOrientation.Horizontal, 0f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(iconTile);

        var stepPill = new MacBorder(
            new MacLabel(stepBadge, MacTypographyRole.Caption1)
            {
                FontWeight = MacFontWeight.Bold,
                Color = MacColor.White
            })
        {
            Padding = new MacThickness(9f, 3f),
            CornerRadius = new MacCornerRadius(10f),
            UseSquircle = false,
            BorderThickness = 0.85f,
            BorderColor = MacColor.FromRgba(255, 255, 255, 0.36),
            Background = new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.20))
        };

        MacElement MakeGlassPill(string label) =>
            new MacBorder(
                new MacLabel(label, MacTypographyRole.Caption1)
                {
                    FontWeight = MacFontWeight.SemiBold,
                    Color = MacColor.White.WithOpacity(0.95)
                })
            {
                Padding = new MacThickness(10f, 3.5f),
                CornerRadius = new MacCornerRadius(11f),
                UseSquircle = false,
                BorderThickness = 0.85f,
                BorderColor = MacColor.FromRgba(255, 255, 255, 0.28),
                Background = new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.15))
            };

        var titleRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            stepPill,
            new MacLabel(title, MacTypographyRole.Title2)
            {
                FontWeight = MacFontWeight.Bold,
                Color = MacColor.White
            });

        var descLabel = new MacLabel(description, MacTypographyRole.Subheadline)
        {
            Color = MacColor.White.WithOpacity(0.88),
            WordWrap = true
        };

        var chipsRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f)
            .AddRange(MakeGlassPill(chipA), MakeGlassPill(chipB));

        var textCol = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(titleRow, descLabel, chipsRow);

        var grid = new MacGrid { ColumnSpacing = 18f };
        grid.Columns.Add(MacGridLength.Auto);
        grid.Columns.Add(MacGridLength.Star(1f));
        grid.Rows.Add(MacGridLength.Auto);
        grid.Add(iconSlot, 0, 0);
        grid.Add(textCol, 0, 1);

        return new TransitionShowcaseSlideCard(grid, gradStart, gradMid, gradEnd, orbColor)
        {
            Padding = new MacThickness(24f, 18f)
        };
    }

    private sealed class TransitionShowcaseSlideCard : MacElement
    {
        private readonly MacColor _gradStart;
        private readonly MacColor _gradMid;
        private readonly MacColor _gradEnd;
        private readonly MacColor _orbColor;

        public TransitionShowcaseSlideCard(
            MacElement content,
            MacColor gradStart,
            MacColor gradMid,
            MacColor gradEnd,
            MacColor orbColor)
        {
            _gradStart = gradStart;
            _gradMid = gradMid;
            _gradEnd = gradEnd;
            _orbColor = orbColor;
            AddChild(content);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            if (Children.Count == 0)
                return;

            MacRect inner = bounds.Deflate(Padding);
            MacElement child = Children[0];
            float childH = child.DesiredSize.Height > 0f
                ? Math.Min(inner.Height, child.DesiredSize.Height)
                : inner.Height;
            float y = inner.Y + Math.Max(0f, (inner.Height - childH) * 0.5f);
            child.Arrange(new MacRect(inner.X, y, inner.Width, childH));
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            var corner = new MacCornerRadius(12f);
            canvas.Save();
            try
            {
                canvas.ClipRoundRect(Bounds, corner, squircle: true);

                var bgBrush = new MacLinearGradientBrush(
                    new MacPoint(0f, 0f),
                    new MacPoint(1f, 1f),
                    new[]
                    {
                        new MacGradientStop(0f, ApplyElementOpacity(_gradStart)),
                        new MacGradientStop(0.55f, ApplyElementOpacity(_gradMid)),
                        new MacGradientStop(1f, ApplyElementOpacity(_gradEnd))
                    });
                canvas.DrawRect(Bounds, bgBrush);

                float w = Bounds.Width;
                float h = Bounds.Height;

                // Soft luminous macOS mesh highlights
                canvas.DrawEllipse(
                    new MacRect(Bounds.X + w * 0.62f, Bounds.Y - h * 0.35f, w * 0.46f, h * 1.25f),
                    new MacSolidBrush(ApplyElementOpacity(_orbColor.WithOpacity(0.26))));
                canvas.DrawEllipse(
                    new MacRect(Bounds.X - w * 0.12f, Bounds.Y + h * 0.42f, w * 0.38f, h * 0.95f),
                    new MacSolidBrush(ApplyElementOpacity(MacColor.White.WithOpacity(0.11))));
            }
            finally
            {
                canvas.Restore();
            }

            canvas.DrawRoundRect(
                Bounds,
                corner,
                fill: null,
                stroke: ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, 0.28)),
                strokeWidth: 1f,
                squircle: true);
        }
    }

    // =========================================================================
    // Section 0: V0.2 Platform & Engine Live Showcase
    // =========================================================================
    private static MacElement BuildV02PlatformAndEngineCard(DemoContext ctx)
    {
        // --- Tile 1: Full-Color Multi-Layer SVG vs. Monochrome Vector Icons ---
        MacSvgIcon colorBrandLogo = MacSvgIcon.FromSvgXml(DemoChrome.BrandLogoSvgXml, 68f);
        int svgLayers = colorBrandLogo.SvgDocument?.ElementCount ?? 0;
        int svgGradients = colorBrandLogo.SvgDocument?.GradientCount ?? 0;

        var monoSparkles = new MacSvgIcon(nameof(MacSvgPresets.Sparkles), 26f)
        {
            UseStrokeMode = true,
            StrokeWidth = 1.75f,
            StrokeColor = MacColor.FromHex("#14B8A6")
        };
        var monoLayers = new MacSvgIcon(nameof(MacSvgPresets.Layers), 26f)
        {
            UseStrokeMode = true,
            StrokeWidth = 1.75f,
            StrokeColor = MacColor.FromHex("#F59E0B")
        };
        var monoShield = new MacSvgIcon(nameof(MacSvgPresets.Shield), 26f)
        {
            UseStrokeMode = true,
            StrokeWidth = 1.75f,
            StrokeColor = MacColor.FromHex("#3B82F6")
        };

        var monoPairCol = new MacStackPanel(MacOrientation.Vertical, 6f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("单色线性图标", "Monochrome Icons"), MacTypographyRole.Caption2) { IsSecondary = true },
            new MacStackPanel(MacOrientation.Horizontal, 10f)
            {
                VerticalChildAlignment = MacVerticalAlignment.Center
            }.AddRange(monoSparkles, monoLayers, monoShield));

        var svgRow = new MacStackPanel(MacOrientation.Horizontal, 16f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            colorBrandLogo,
            monoPairCol);

        var svgHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("彩色多层 SVG", "Full-Color SVG"), MacTypographyRole.Headline),
            new DemoChrome.StatusChip(
                DemoStrings.F("{0} 图层 · {1} 渐变", "{0} layers · {1} gradients", svgLayers, svgGradients),
                highlight: true));

        var svgTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                svgHeaderRow,
                svgRow,
                new MacLabel(
                    DemoStrings.T(
                        "直接解析完整 SVG 文档，支持线性/径向渐变、裁剪路径与多图层叠加，也能与经典单色矢量图标混排。",
                        "Renders multi-layer SVG documents with linear/radial gradients and clip paths right beside monochrome vector icons."),
                    MacTypographyRole.Caption1)
                {
                    IsSecondary = true,
                    WordWrap = true
                }),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Tile 2: Animated Multi-Frame Image (MacImage + MacAnimatedImageData) ---
        MacImageSource pulsingBadgeSource = CreatePulsingBadgeImageSource();
        var animatedBadge = new MacImage(pulsingBadgeSource, MacImageStretch.Uniform)
        {
            Width = 76f,
            Height = 76f,
            CornerRadius = new MacCornerRadius(16f),
            UseSquircle = true,
            PlayAnimation = true
        };

        var animHeaderRow = new MacStackPanel(MacOrientation.Horizontal, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(DemoStrings.T("多帧动图播放", "Animated Image"), MacTypographyRole.Headline),
            new DemoChrome.StatusChip(
                DemoStrings.F("{0} 帧循环", "{0}-Frame Loop", animatedBadge.FrameCount),
                highlight: false));

        var playPauseBtn = new MacPushButton(
            DemoStrings.T("暂停动图", "Pause"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        playPauseBtn.Clicked += () =>
        {
            animatedBadge.PlayAnimation = !animatedBadge.PlayAnimation;
            playPauseBtn.Text = animatedBadge.PlayAnimation
                ? DemoStrings.T("暂停动图", "Pause")
                : DemoStrings.T("继续播放", "Play");
        };

        var resetAnimBtn = new MacPushButton(
            DemoStrings.T("回到首帧", "Reset"),
            MacButtonVariant.Secondary,
            ControlSize.Small);
        resetAnimBtn.Clicked += () => animatedBadge.ResetAnimation();

        var animControlsCol = new MacStackPanel(MacOrientation.Vertical, 8f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(
            new MacLabel(
                DemoStrings.T(
                    "由 4 帧渐变像素序列实时驱动，兼容多帧 GIF 与动态 WebP。",
                    "Driven live by a 4-frame procedural gradient sequence — works seamlessly with animated GIF & WebP."),
                MacTypographyRole.Caption1)
            {
                IsSecondary = true,
                WordWrap = true
            },
            new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f).AddRange(playPauseBtn, resetAnimBtn));

        var animContentGrid = new MacGrid { ColumnSpacing = 14f };
        animContentGrid.Columns.Add(MacGridLength.Auto);
        animContentGrid.Columns.Add(MacGridLength.Star(1f));
        animContentGrid.Rows.Add(MacGridLength.Auto);
        animContentGrid.Add(animatedBadge, 0, 0);
        animContentGrid.Add(animControlsCol, 0, 1);

        var animTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                animHeaderRow,
                animContentGrid),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Tile 3: OS Native File Picker & Multi-Window Child Window ---
        var pickerReadout = new MacLabel(
            DemoStrings.T(
                "尚未选择文件 · 快捷键：Ctrl+Shift+D 切换深浅色，Ctrl+Shift+G 切换液态玻璃",
                "No file picked yet · Hotkeys: Ctrl+Shift+D Dark Mode, Ctrl+Shift+G Liquid Glass"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var openFileBtn = new MacPushButton(
            DemoStrings.T("打开文件", "Open File"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Folder
        };
        openFileBtn.Clicked += () =>
        {
            if (!MacFileDialog.HasProvider)
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("当前为离线环境，桌面窗口运行时可直接打开系统文件选择器。", "Native file pickers are available when running in a desktop window."),
                    MacAlertSeverity.Info,
                    3.0);
                return;
            }

            var filters = new[]
            {
                new MacFileDialogFilter(DemoStrings.T("常用图片", "Images"), "png", "jpg", "jpeg", "gif", "webp", "svg"),
                new MacFileDialogFilter(DemoStrings.T("代码与文本", "Code & Text"), "cs", "json", "md", "txt"),
                new MacFileDialogFilter(DemoStrings.T("所有文件", "All Files"), "*")
            };

            MacFileDialogResult result = MacFileDialog.OpenFile(
                title: DemoStrings.T("选择一个文件", "Choose a File"),
                filters: filters);

            if (result.Confirmed && !string.IsNullOrEmpty(result.FirstPath))
            {
                string fileName = Path.GetFileName(result.FirstPath!);
                pickerReadout.Text = DemoStrings.F("已选文件：{0}", "Selected file: {0}", result.FirstPath!);
                ctx.ToastManager.Success(DemoStrings.F("已选择文件：{0}", "Opened file: {0}", fileName));
            }
            else
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("已取消文件选择。", "File selection cancelled."),
                    MacAlertSeverity.Info,
                    2.0);
            }
        };

        var pickFolderBtn = new MacPushButton(
            DemoStrings.T("选择文件夹", "Pick Folder"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Folder
        };
        pickFolderBtn.Clicked += () =>
        {
            if (!MacFileDialog.HasProvider)
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("当前为离线环境，桌面窗口运行时可直接打开系统文件夹选择器。", "Native folder pickers are available when running in a desktop window."),
                    MacAlertSeverity.Info,
                    3.0);
                return;
            }

            MacFileDialogResult result = MacFileDialog.OpenFolder(
                title: DemoStrings.T("选择一个文件夹", "Choose a Folder"));

            if (result.Confirmed && !string.IsNullOrEmpty(result.FirstPath))
            {
                pickerReadout.Text = DemoStrings.F("已选目录：{0}", "Selected folder: {0}", result.FirstPath!);
                ctx.ToastManager.Success(DemoStrings.F("已选择目录：{0}", "Picked folder: {0}", result.FirstPath!));
            }
            else
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("已取消文件夹选择。", "Folder selection cancelled."),
                    MacAlertSeverity.Info,
                    2.0);
            }
        };

        int childWindowCounter = 0;
        var childWindowBtn = new MacPushButton(
            DemoStrings.T("打开独立子窗口", "Open Child Window"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Layers
        };
        childWindowBtn.Clicked += () =>
        {
            if (MacWindowManager.Host == null)
            {
                ctx.ToastManager.Show(
                    DemoStrings.T("独立子窗口需要在桌面窗口模式下体验。", "Open Child Window requires an interactive desktop window session."),
                    MacAlertSeverity.Info,
                    2.8);
                return;
            }

            int number = ++childWindowCounter;
            var childOptions = new MacWindowOptions
            {
                Title = DemoStrings.F("独立子窗口 #{0}", "Child Window #{0}", number),
                Width = 480,
                Height = 320,
                MinWidth = 360,
                MinHeight = 240,
                BorderlessCustomChrome = true,
                Resizable = true,
                StartCentered = true,
                Icon = DemoChrome.GetBrandWindowIcon(),
                Backdrop = MacConfig.Backdrop
            };

            MacWindowManager.Open(
                childOptions,
                childRoot =>
                {
                    var childThemeBtn = new MacPushButton(
                        DemoStrings.T("同步切换深浅色", "Toggle Dark Mode"),
                        MacButtonVariant.Primary,
                        ControlSize.Small)
                    {
                        Icon = MacIconGlyph.Moon
                    };
                    childThemeBtn.Clicked += () => MacConfig.ToggleDarkMode();

                    var childCloseBtn = new MacPushButton(
                        DemoStrings.T("关闭子窗口", "Close Window"),
                        MacButtonVariant.Secondary,
                        ControlSize.Small);
                    childCloseBtn.Clicked += () => childRoot.AttachedWindow?.Close();

                    return new MacCard(
                        DemoStrings.F("欢迎来到独立子窗口 #{0}", "Welcome to Child Window #{0}", number),
                        DemoStrings.T("与主窗口实时共享主题、语言与强调色", "Shares live theme, language, and accent with the main window"))
                    {
                        Content = new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(
                            new MacLabel(
                                DemoStrings.T(
                                    "由 MacWindowManager 创建并托管，关闭时自动释放资源，无需手写窗口生命周期样板代码。",
                                    "Managed by MacWindowManager with automatic theme sync and clean resource disposal on close."),
                                MacTypographyRole.Body)
                            {
                                IsSecondary = true,
                                WordWrap = true
                            },
                            new MacStackPanel(MacOrientation.Horizontal, 10f)
                            {
                                VerticalChildAlignment = MacVerticalAlignment.Center
                            }.AddRange(childThemeBtn, childCloseBtn))
                    }.WithMargin(18f);
                },
                owner: ctx.Root);

            pickerReadout.Text = DemoStrings.F(
                "当前已打开 {0} 个托管窗口（主窗口与子窗口主题实时联动）",
                "{0} managed windows open (theme synced across windows)",
                MacWindowManager.Windows.Count);
            ctx.ToastManager.Success(DemoStrings.F("已打开独立子窗口 #{0}。", "Opened Child Window #{0}.", number));
        };

        var pickerAndWindowTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
                new MacLabel(DemoStrings.T("系统文件选择与多窗口", "Native Pickers & Multi-Window"), MacTypographyRole.Headline),
                new MacLabel(
                    DemoStrings.T(
                        "直接调用操作系统原生文件与目录对话框，或拉起与主窗口同步主题的独立子窗口。",
                        "Invoke native OS file/folder pickers or spawn secondary windows synchronized with the main window theme."),
                    MacTypographyRole.Caption1)
                {
                    IsSecondary = true,
                    WordWrap = true
                },
                new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f).AddRange(openFileBtn, pickFolderBtn, childWindowBtn),
                pickerReadout),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Tile 4: Native Control Host Preview (WebView2 / VLC / Child Window Slot) ---
        var nativeHostPreview = new MacNativeControlHost(
            placeholderText: DemoStrings.T(
                "原生控件槽位（可嵌入 WebView2 / VLC / 原生子窗口）",
                "Native Control Slot (WebView2 / VLC / Child Window)"))
        {
            Height = 112f,
            CornerRadius = 10f
        };

        var nativeHostTile = new ThemedSurfaceBox(
            new MacStackPanel(MacOrientation.Vertical, 8f).AddRange(
                new MacStackPanel(MacOrientation.Horizontal, 8f)
                {
                    VerticalChildAlignment = MacVerticalAlignment.Center
                }.AddRange(
                    new MacLabel(DemoStrings.T("原生控件嵌入预览", "Native Control Host"), MacTypographyRole.Headline),
                    new MacTag("HWND / X11", MacTagColor.Blue)),
                nativeHostPreview,
                new MacLabel(
                    DemoStrings.T(
                        "自动按布局和高分屏比例同步物理像素区域；未挂载句柄或离线渲染时显示占位预览。",
                        "Automatically syncs HiDPI physical pixel bounds; displays a clean preview card when detached."),
                    MacTypographyRole.Caption1)
                {
                    IsSecondary = true,
                    WordWrap = true
                }),
            cornerRadius: 10f,
            useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        // --- Row 3: Dirty-Rect Partial Repaint & Accessibility Tree Live Readout ---
        var partialRepaintSwitch = new MacSwitch(
            ctx.Root.EnablePartialRepaint,
            DemoStrings.T("局部脏矩形重绘", "Partial Repaint"),
            ControlSize.Small);
        partialRepaintSwitch.SnapAnimation();

        var telemetryLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void RefreshEngineReadout()
        {
            var a11yBuilder = new MacAccessibilityTreeBuilder(ctx.Root);
            MacAccessibilityNode rootNode = a11yBuilder.BuildAccessibilityTree();
            int nodeCount = CountAccessibilityNodes(rootNode);
            string repaintState = !ctx.Root.EnablePartialRepaint
                ? DemoStrings.T("全量重绘", "Full Repaint")
                : ctx.Root.SupportsPartialRepaint
                    ? DemoStrings.T("已开启", "Enabled")
                    : DemoStrings.T("GPU 多缓冲自动全帧防闪烁", "Auto Full-Frame (GPU Swapchain)");
            string lastMode = ctx.Root.LastFrameWasPartialRepaint
                ? DemoStrings.T("上一帧：局部裁剪", "Last frame: Partial")
                : DemoStrings.T("上一帧：全屏", "Last frame: Full");

            telemetryLabel.Text = DemoStrings.F(
                "脏矩形重绘：{0}（累计 {1} 帧局部刷新 · {2}）  ·  无障碍辅助树：{3} 个可见节点",
                "Dirty-Rect Repaint: {0} ({1} partial frames · {2})  ·  Accessibility Tree: {3} live nodes",
                repaintState,
                ctx.Root.PartialRepaintFrameCount,
                lastMode,
                nodeCount);
        }

        partialRepaintSwitch.Toggled += enabled =>
        {
            ctx.Root.EnablePartialRepaint = enabled;
            RefreshEngineReadout();
        };

        var refreshStatsBtn = new MacPushButton(
            DemoStrings.T("刷新读数", "Refresh"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Info
        };
        refreshStatsBtn.Clicked += () =>
        {
            RefreshEngineReadout();
            ctx.ToastManager.Show(
                DemoStrings.T("已更新局部重绘与无障碍树统计。", "Updated partial repaint & accessibility tree readout."),
                MacAlertSeverity.Info,
                1.8);
        };

        RefreshEngineReadout();

        var telemetryRowGrid = new MacGrid { ColumnSpacing = 12f };
        telemetryRowGrid.Columns.Add(MacGridLength.Auto);
        telemetryRowGrid.Columns.Add(MacGridLength.Star(1f));
        telemetryRowGrid.Columns.Add(MacGridLength.Auto);
        telemetryRowGrid.Rows.Add(MacGridLength.Auto);
        telemetryRowGrid.Add(partialRepaintSwitch, 0, 0);
        telemetryRowGrid.Add(telemetryLabel, 0, 1);
        telemetryRowGrid.Add(refreshStatsBtn, 0, 2);

        var telemetryStrip = new FirstRenderTelemetryBox(telemetryRowGrid, RefreshEngineReadout)
        {
            Padding = new MacThickness(14f, 10f)
        };

        var cardBody = new MacStackPanel(MacOrientation.Vertical, 12f).AddRange(
            DemoChrome.CreateTwoColumnGrid(svgTile, animTile, 14f),
            DemoChrome.CreateTwoColumnGrid(pickerAndWindowTile, nativeHostTile, 14f),
            telemetryStrip);

        return new MacCard(
            DemoStrings.T("V0.2 新能力体验", "V0.2 Platform & Engine"),
            DemoStrings.T(
                "彩色多层 SVG、多帧动图、系统原生文件选择、独立子窗口、原生控件嵌入与无障碍/局部重绘状态",
                "Full-color SVG, animated images, native file pickers, child windows, native control host & live engine stats"))
        {
            Content = cardBody
        };
    }

    private static MacImageSource CreatePulsingBadgeImageSource()
    {
        const int size = 76;
        const int frameCount = 4;
        var frames = new MacAnimatedImageFrame[frameCount];

        MacColor obsidian = MacColor.FromHex("#111622");
        MacColor teal = MacColor.FromHex("#14B8A6");
        MacColor mint = MacColor.FromHex("#5EEAD4");
        MacColor gold = MacColor.FromHex("#F59E0B");

        for (int f = 0; f < frameCount; f++)
        {
            double phase = f * (Math.PI * 0.5);
            double pulse = 0.5 + 0.5 * Math.Sin(phase);
            double ringRadius = 0.24 + 0.14 * pulse;
            byte[] pixels = new byte[size * size * 4];

            for (int y = 0; y < size; y++)
            {
                double ny = (double)y / (size - 1);
                int row = y * size * 4;

                for (int x = 0; x < size; x++)
                {
                    double nx = (double)x / (size - 1);
                    double dx = nx - 0.5;
                    double dy = ny - 0.5;
                    double dist = Math.Sqrt(dx * dx + dy * dy);

                    MacColor c = MacColor.Lerp(obsidian, MacColor.FromHex("#1B2436"), ny);

                    double tealGlow = Math.Exp(-((nx - (0.34 + 0.08 * pulse)) * (nx - (0.34 + 0.08 * pulse)) +
                                                 (ny - 0.36) * (ny - 0.36)) * 8.5);
                    c = MacColor.Lerp(c, teal, tealGlow * (0.55 + 0.30 * pulse));

                    double goldGlow = Math.Exp(-((nx - (0.68 - 0.08 * pulse)) * (nx - (0.68 - 0.08 * pulse)) +
                                                 (ny - 0.66) * (ny - 0.66)) * 9.5);
                    c = MacColor.Lerp(c, gold, goldGlow * (0.42 + 0.28 * (1.0 - pulse)));

                    double ringDist = Math.Abs(dist - ringRadius);
                    double ringMask = Math.Exp(-(ringDist * ringDist) * 260.0);
                    c = MacColor.Lerp(c, mint, ringMask * 0.72);

                    double coreMask = Math.Exp(-(dist * dist) * 42.0);
                    c = MacColor.Lerp(c, MacColor.White, coreMask * (0.28 + 0.22 * pulse));

                    int idx = row + x * 4;
                    pixels[idx + 0] = c.B;
                    pixels[idx + 1] = c.G;
                    pixels[idx + 2] = c.R;
                    pixels[idx + 3] = 255;
                }
            }

            frames[f] = new MacAnimatedImageFrame(pixels, size, size, durationMs: 320);
        }

        return MacImageSource.FromAnimatedData(new MacAnimatedImageData(frames, repetitionCount: 0), "v02-pulsing-badge");
    }

    private static int CountAccessibilityNodes(MacAccessibilityNode node)
    {
        int total = 1;
        for (int i = 0; i < node.Children.Count; i++)
            total += CountAccessibilityNodes(node.Children[i]);
        return total;
    }

    private sealed class FirstRenderTelemetryBox : MacElement
    {
        private readonly Action _onFirstRender;
        private bool _refreshedOnce;

        public FirstRenderTelemetryBox(MacElement content, Action onFirstRender)
        {
            _onFirstRender = onFirstRender;
            AddChild(content);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (!_refreshedOnce)
            {
                _refreshedOnce = true;
                _onFirstRender();
            }

            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacColor fill = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.045)
                : MacColor.FromRgba(0, 0, 0, 0.028);
            MacColor border = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.12)
                : theme.BorderLow;

            canvas.DrawRoundRect(
                Bounds,
                new MacCornerRadius(10f),
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 1f,
                squircle: true);
        }
    }

    // =========================================================================
    // Section 1: Experimental Features — macOS Genie Effect & System Tray
    // =========================================================================
    private static MacElement BuildExperimentalGenieCard(DemoContext ctx)
    {
        bool syncingExp = false;

        // --- Right Column: Live MacGenieMeshCalculator Multi-Effect Warp Diagram ---
        var previewWidget = new GenieCurvePreviewWidget
        {
            Height = 220f,
            Progress = 0.46f,
            Effect = MacConfig.MinimizeEffect == MacWindowMinimizeEffect.None
                ? MacWindowMinimizeEffect.Genie
                : MacConfig.MinimizeEffect
        };

        var warpReadout = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void RefreshWarpReadout(float p, MacWindowMinimizeEffect visualEffect)
        {
            int pct = (int)Math.Round(p * 100f);
            MacWindowMinimizeEffect effective = visualEffect == MacWindowMinimizeEffect.None
                ? MacWindowMinimizeEffect.Genie
                : visualEffect;
            string modeName = ShowcaseWindowFactory.GetMinimizeEffectDisplayName(effective, compact: true);
            warpReadout.Text = DemoStrings.F(
                "动画进度 {0}% · {1}网格预览",
                "Progress {0}% · {1} mesh preview",
                pct,
                modeName);
        }

        RefreshWarpReadout(previewWidget.Progress, previewWidget.Effect);

        var warpSlider = new MacSlider(0d, 0.90d, previewWidget.Progress);
        warpSlider.ValueChanged += v =>
        {
            float p = (float)v;
            previewWidget.Progress = p;
            RefreshWarpReadout(p, previewWidget.Effect);
        };

        var rightCol = new MacStackPanel(MacOrientation.Vertical, 8f)
            .AddRange(previewWidget, warpSlider, warpReadout);

        // --- Left Column: Experimental Settings, Duration & System Tray Controls ---
        var badgesRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f).AddRange(
            new MacTag(DemoStrings.T("6 种最小化动效", "6 Minimize Modes"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles),
            new MacTag(DemoStrings.T("实时网格求解", "Live Mesh Solver"), MacTagColor.Blue, icon: MacIconGlyph.Layers),
            new MacTag(DemoStrings.T("系统托盘", "System Tray"), MacTagColor.Green, icon: MacIconGlyph.Bell));

        var expCaption = new MacLabel(
            DemoStrings.T(
                "拖动右侧进度条可实时观察神奇效果、缩放、轻滑淡出、旋涡吸点与轻翻折的三角网格变形轨迹，并配合系统托盘快速触发预览。",
                "Scrub the progress slider to inspect real-time triangle-mesh geometry for Genie, Scale, Fade Slide, Suck Vortex, and Flip Collapse, paired with native system tray controls."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var genieSwitch = new MacSwitch(
            MacConfig.MinimizeEffect != MacWindowMinimizeEffect.None,
            DemoStrings.T("启用自定义最小化动画", "Enable Custom Minimize Effect"),
            ControlSize.Regular);
        genieSwitch.SnapAnimation();

        var modeLabel = new MacLabel(
            DemoStrings.T("最小化动画样式（6 种）", "Minimize Animation Style (6 Modes)"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        MacPopUpButton modePicker = ShowcaseWindowFactory.CreateMinimizeEffectPopUp(ControlSize.Small);

        int initialExpDurationMs = MathHelper.Clamp(MacConfig.MinimizeDurationMs, 120, 800);
        var durationLabel = new MacLabel(
            DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", initialExpDurationMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        var durationSlider = new MacSlider(120d, 800d, initialExpDurationMs);

        var traySwitch = new MacSwitch(
            ctx.IsTrayIconVisible,
            DemoStrings.T("显示系统托盘图标", "Show System Tray Icon"),
            ControlSize.Small);
        traySwitch.SnapAnimation();

        var previewBtn = new MacPushButton(
            DemoStrings.T("立即预览最小化", "Preview Minimize"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewBtn.Clicked += () => ShowcaseWindowFactory.PlayMinimizeEffectPreview(ctx);

        var drawerBtn = new MacPushButton(
            DemoStrings.T("打开外观与设置", "Open Settings"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Settings
        };
        drawerBtn.Clicked += () => ctx.OpenDrawer();

        var trayToastBtn = new MacPushButton(
            DemoStrings.T("发送托盘通知", "Send Tray Notice"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Bell
        };
        trayToastBtn.Clicked += () => ctx.SendTrayNotification();

        var actionRow = new MacWrapPanel(MacOrientation.Horizontal, 8f, 8f)
            .AddRange(previewBtn, drawerBtn, trayToastBtn);

        var trayPill = new ThemedSurfaceBox(traySwitch, cornerRadius: 9f, useSubtleTint: true)
        {
            Padding = new MacThickness(12f, 8f)
        };

        genieSwitch.Toggled += enabled =>
        {
            if (syncingExp) return;
            MacWindowMinimizeEffect next = enabled ? MacWindowMinimizeEffect.Genie : MacWindowMinimizeEffect.None;
            MacConfig.SetMinimizeEffect(next);
        };

        modePicker.SelectionChanged += opt =>
        {
            if (syncingExp || opt == null) return;
            if (Enum.TryParse<MacWindowMinimizeEffect>(opt.Value, ignoreCase: true, out MacWindowMinimizeEffect parsed))
                MacConfig.SetMinimizeEffect(parsed);
        };

        durationSlider.ValueChanged += v =>
        {
            int ms = MathHelper.Clamp((int)Math.Round(v), 120, 800);
            durationLabel.Text = DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", ms);
            if (syncingExp) return;
            MacConfig.SetMinimizeEffect(MacConfig.MinimizeEffect, ms);
        };

        traySwitch.Toggled += visible =>
        {
            if (syncingExp) return;
            ctx.SetTrayIconVisible(visible);
        };

        ShowcaseWindowFactory.RegisterMinimizeEffectSync(ctx, (effect, ms) =>
        {
            if (syncingExp) return;
            syncingExp = true;
            try
            {
                genieSwitch.IsOn = effect != MacWindowMinimizeEffect.None;
                int targetIndex = ShowcaseWindowFactory.GetMinimizeEffectIndex(effect);
                if (modePicker.SelectedIndex != targetIndex)
                    modePicker.SelectedIndex = targetIndex;

                int clampedMs = MathHelper.Clamp(ms, 120, 800);
                durationSlider.Value = clampedMs;
                durationLabel.Text = DemoStrings.F("动画时长：{0} 毫秒", "Duration: {0} ms", clampedMs);

                MacWindowMinimizeEffect diagramEffect = effect == MacWindowMinimizeEffect.None
                    ? MacWindowMinimizeEffect.Genie
                    : effect;
                previewWidget.Effect = diagramEffect;
                RefreshWarpReadout(previewWidget.Progress, diagramEffect);
            }
            finally
            {
                syncingExp = false;
            }
        });

        ctx.RegisterExperimentalSync((_, _, trayOn) =>
        {
            if (syncingExp) return;
            syncingExp = true;
            try
            {
                traySwitch.IsOn = trayOn;
            }
            finally
            {
                syncingExp = false;
            }
        });

        var leftCol = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(
            badgesRow,
            expCaption,
            genieSwitch,
            modeLabel,
            modePicker,
            durationLabel,
            durationSlider,
            actionRow,
            trayPill);

        return new MacCard(
            DemoStrings.T("窗口最小化动画与系统托盘", "Window Minimize Effects & System Tray"),
            DemoStrings.T(
                "开启后窗口最小化与还原会呈现柔和的曲线缩放动画，并支持系统托盘通知",
                "Smooth curved minimize/restore animations with system tray notifications"))
        {
            Content = DemoChrome.CreateWeightedTwoColumnGrid(leftCol, rightCol, 1.25f, 0.95f, 18f)
        };
    }

    // =========================================================================
    // Section 2: Xcode Code Editor (MacCodeEditor) & Shortcut Recorders (MacKeyRecorder)
    // =========================================================================
    private static MacElement BuildCodeEditorAndKeyRecorderCard(DemoContext ctx)
    {
        var body = new MacStackPanel(MacOrientation.Vertical, 12f);

        const string CSharpSnippet =
            "using MacUI.Sharp.Abstractions;\n" +
            "using MacUI.Sharp.Controls;\n" +
            "using MacUI.Sharp.Theme;\n\n" +
            "namespace MacUI.Sharp.Studio;\n\n" +
            "// Xcode-grade syntax highlighting & Genie Effect configuration\n" +
            "public sealed class ProStudioHost\n" +
            "{\n" +
            "    public static MacWindowTransitionOptions CreateGenie()\n" +
            "    {\n" +
            "        var theme = MacTheme.Create(MacThemeMode.Dark, MacVisualStyle.LiquidGlass);\n" +
            "        return new MacWindowTransitionOptions\n" +
            "        {\n" +
            "            MinimizeEffect = MacWindowMinimizeEffect.Genie,\n" +
            "            DurationMs = 360,\n" +
            "            MeshColumns = 24,\n" +
            "            MeshRows = 32\n" +
            "        };\n" +
            "    }\n" +
            "}";

        const string JsonSnippet =
            "{\n" +
            "  \"framework\": \"MacUI.Sharp\",\n" +
            "  \"targets\": [\"net48\", \"net8.0\", \"net9.0\", \"net10.0\", \"net11.0\"],\n" +
            "  \"theme\": {\n" +
            "    \"visualStyle\": \"LiquidGlass\",\n" +
            "    \"accent\": \"AppleBlue\",\n" +
            "    \"squircleCorners\": true\n" +
            "  },\n" +
            "  \"experimental\": {\n" +
            "    \"minimizeEffect\": \"Genie\",\n" +
            "    \"durationMs\": 360,\n" +
            "    \"trayIconEnabled\": true\n" +
            "  }\n" +
            "}";

        const string SqlSnippet =
            "-- Query active macOS Studio controls & rendering telemetry\n" +
            "SELECT c.ControlName, c.Category, COUNT(t.FrameId) AS SampleCount,\n" +
            "       AVG(t.FrameTimeMs) AS AvgFrameMs\n" +
            "FROM StudioControls AS c\n" +
            "INNER JOIN RenderTelemetry AS t ON t.ControlId = c.Id\n" +
            "WHERE c.SupportsNet48 = 1 AND c.VisualStyle IN ('Classic', 'LiquidGlass')\n" +
            "GROUP BY c.ControlName, c.Category\n" +
            "ORDER BY AvgFrameMs ASC;";

        const string XmlSnippet =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<!-- MacUI.Sharp Multi-Targeting Workspace Manifest -->\n" +
            "<MacWorkspace Name=\"ProStudio\" VisualStyle=\"LiquidGlass\">\n" +
            "  <Transition Effect=\"Genie\" DurationMs=\"360\" Mesh=\"24x32\" />\n" +
            "  <Controls Count=\"125\" Localization=\"zh-CN;en-US\">\n" +
            "    <Control Name=\"MacCodeEditor\" SyntaxHighlight=\"true\" />\n" +
            "    <Control Name=\"MacPropertyGrid\" Categories=\"true\" />\n" +
            "  </Controls>\n" +
            "</MacWorkspace>";

        const string MarkdownSnippet =
            "# MacUI.Sharp Pro Studio\n\n" +
            "Built for **.NET Framework 4.8** and **.NET 8 – 11** with zero warnings.\n\n" +
            "- `MacCodeEditor` — Syntax highlighting, bracket matching & search highlight\n" +
            "- `MacPropertyGrid` — Collapsible categories & 7 built-in property editors\n" +
            "- `MacSvgIcon` — Built-in vector icons with 26 crisp presets\n\n" +
            "```csharp\n" +
            "var icon = new MacSvgIcon(MacSvgPresets.Sparkles, 48f);\n" +
            "```";

        var codeEditor = new MacCodeEditor
        {
            Height = 250f,
            Language = MacCodeLanguage.CSharp,
            ShowLineNumbers = true,
            HighlightCurrentLine = true,
            HighlightMatchingBrackets = true,
            FontSize = 12.5f,
            Text = CSharpSnippet
        };

        var langSeg = new MacSegmentedControl("C#", "JSON", "SQL", "XML", "Markdown")
        {
            Size = ControlSize.Small,
            SelectedIndex = 0
        };
        langSeg.SnapAnimation();

        var searchField = new MacSearchField(DemoStrings.T("搜索代码关键字...", "Find in code..."))
        {
            Size = ControlSize.Small,
            MinWidth = 170f
        };

        var matchChip = new DemoChrome.StatusChip(DemoStrings.T("0 处匹配", "0 hits"), highlight: false);

        var readOnlySwitch = new MacSwitch(
            false,
            DemoStrings.T("只读模式", "Read-Only"),
            ControlSize.Small);
        readOnlySwitch.SnapAnimation();

        var editorStatusLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        void RefreshCodeTelemetry()
        {
            int hits = codeEditor.HighlightMatchCount;
            matchChip.Text = string.IsNullOrEmpty(codeEditor.HighlightQuery)
                ? DemoStrings.T("搜索", "Search")
                : DemoStrings.F("{0} 处匹配", "{0} hits", hits);

            editorStatusLabel.Text = DemoStrings.F(
                "第 {0} 行，第 {1} 列 · 共 {2} 行 · {3} · {4}",
                "Ln {0}, Col {1} · {2} lines · {3} · {4}",
                codeEditor.CaretLine + 1,
                codeEditor.CaretColumn + 1,
                codeEditor.LineCount,
                codeEditor.Language.ToString(),
                codeEditor.IsReadOnly
                    ? DemoStrings.T("只读", "Read-Only")
                    : DemoStrings.T("可编辑", "Editable"));
        }

        langSeg.SelectedIndexChanged += idx =>
        {
            switch (idx)
            {
                case 1:
                    codeEditor.Language = MacCodeLanguage.Json;
                    codeEditor.Text = JsonSnippet;
                    break;
                case 2:
                    codeEditor.Language = MacCodeLanguage.Sql;
                    codeEditor.Text = SqlSnippet;
                    break;
                case 3:
                    codeEditor.Language = MacCodeLanguage.Xml;
                    codeEditor.Text = XmlSnippet;
                    break;
                case 4:
                    codeEditor.Language = MacCodeLanguage.Markdown;
                    codeEditor.Text = MarkdownSnippet;
                    break;
                default:
                    codeEditor.Language = MacCodeLanguage.CSharp;
                    codeEditor.Text = CSharpSnippet;
                    break;
            }
            codeEditor.ScrollOffsetY = 0f;
            RefreshCodeTelemetry();
        };

        searchField.TextChanged += query =>
        {
            codeEditor.HighlightQuery = query;
            RefreshCodeTelemetry();
        };

        readOnlySwitch.Toggled += ro =>
        {
            codeEditor.IsReadOnly = ro;
            RefreshCodeTelemetry();
        };

        codeEditor.CaretMoved += (_, _) => RefreshCodeTelemetry();
        codeEditor.TextChanged += _ => RefreshCodeTelemetry();

        // Pre-populate a subtle query hint or start clean; let's highlight "Genie" on load so amber match highlights shine immediately!
        searchField.Text = "Genie";
        RefreshCodeTelemetry();

        var rightControls = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(matchChip, readOnlySwitch);

        var editorToolbar = new MacGrid { ColumnSpacing = 10f };
        editorToolbar.Columns.Add(MacGridLength.Auto);
        editorToolbar.Columns.Add(MacGridLength.Star(1f));
        editorToolbar.Columns.Add(MacGridLength.Auto);
        editorToolbar.Rows.Add(MacGridLength.Auto);
        editorToolbar.Add(langSeg, 0, 0);
        editorToolbar.Add(searchField, 0, 1);
        editorToolbar.Add(rightControls, 0, 2);

        // --- Sub-section: MacKeyRecorder Showcase ---
        var recorderHeader = new MacGrid { ColumnSpacing = 10f };
        recorderHeader.Columns.Add(MacGridLength.Star(1f));
        recorderHeader.Columns.Add(MacGridLength.Auto);
        recorderHeader.Rows.Add(MacGridLength.Auto);

        recorderHeader.Add(
            new MacLabel(
                DemoStrings.T("快捷键录制（MacKeyRecorder）", "Shortcut Recorder (MacKeyRecorder)"),
                MacTypographyRole.Headline),
            0,
            0);

        var macSymbolsSwitch = new MacSwitch(
            true,
            DemoStrings.T("使用 macOS 键帽符号 (⌘⇧K)", "Mac Keycap Symbols (⌘⇧K)"),
            ControlSize.Small);
        macSymbolsSwitch.SnapAnimation();
        recorderHeader.Add(macSymbolsSwitch, 0, 1);

        var spotlightRecorder = new MacKeyRecorder(
            new MacKeyGesture(MacKey.K, MacKeyModifiers.Meta | MacKeyModifiers.Shift),
            ControlSize.Regular)
        {
            RequireModifier = true,
            UseMacSymbols = true
        };

        var buildRecorder = new MacKeyRecorder(
            new MacKeyGesture(MacKey.B, MacKeyModifiers.Meta),
            ControlSize.Regular)
        {
            RequireModifier = true,
            UseMacSymbols = true
        };

        var genieRecorder = new MacKeyRecorder(
            new MacKeyGesture(MacKey.G, MacKeyModifiers.Alt | MacKeyModifiers.Meta),
            ControlSize.Regular)
        {
            RequireModifier = true,
            UseMacSymbols = true
        };

        var recorderReadout = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        string FormatBinding(MacKeyRecorder recorder) =>
            recorder.Gesture.IsEmpty
                ? DemoStrings.T("未绑定", "Unbound")
                : recorder.Gesture.FormatDisplay(recorder.UseMacSymbols);

        void RefreshRecorderReadout(string? recentAction = null)
        {
            string summary = DemoStrings.F(
                "当前快捷键：快捷搜索 {0} · 构建项目 {1} · 神奇效果 {2}",
                "Shortcuts: Quick Search {0} · Build {1} · Genie {2}",
                FormatBinding(spotlightRecorder),
                FormatBinding(buildRecorder),
                FormatBinding(genieRecorder));

            recorderReadout.Text = string.IsNullOrEmpty(recentAction)
                ? summary
                : recentAction + "  |  " + summary;
        }

        void WireRecorder(MacKeyRecorder recorder, string actionName)
        {
            recorder.GestureChanged += gesture =>
            {
                string formatted = gesture.IsEmpty
                    ? DemoStrings.T("已清除", "Cleared")
                    : gesture.FormatDisplay(recorder.UseMacSymbols);
                string note = DemoStrings.F(
                    "已更新「{0}」快捷键：{1}",
                    "Updated '{0}' shortcut: {1}",
                    actionName,
                    formatted);
                RefreshRecorderReadout(note);
                ctx.ToastManager.Show(note, MacAlertSeverity.Info, 2.0);
            };
        }

        WireRecorder(spotlightRecorder, DemoStrings.T("快捷搜索", "Quick Search"));
        WireRecorder(buildRecorder, DemoStrings.T("构建项目", "Build Project"));
        WireRecorder(genieRecorder, DemoStrings.T("切换神奇效果", "Toggle Genie"));

        macSymbolsSwitch.Toggled += useMac =>
        {
            spotlightRecorder.UseMacSymbols = useMac;
            buildRecorder.UseMacSymbols = useMac;
            genieRecorder.UseMacSymbols = useMac;
            RefreshRecorderReadout();
        };

        RefreshRecorderReadout();

        MacElement MakeRecorderCard(string title, string desc, MacKeyRecorder recorder)
        {
            var stack = new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
                new MacLabel(title, MacTypographyRole.Callout) { FontWeight = MacFontWeight.SemiBold },
                new MacLabel(desc, MacTypographyRole.Caption2) { IsSecondary = true },
                recorder);

            return new ThemedSurfaceBox(stack, cornerRadius: 9f, useSubtleTint: true)
            {
                Padding = new MacThickness(12f, 10f)
            };
        }

        var recorderGrid = new MacGrid { ColumnSpacing = 12f };
        recorderGrid.Columns.Add(MacGridLength.Star(1f));
        recorderGrid.Columns.Add(MacGridLength.Star(1f));
        recorderGrid.Columns.Add(MacGridLength.Star(1f));
        recorderGrid.Rows.Add(MacGridLength.Auto);

        recorderGrid.Add(
            MakeRecorderCard(
                DemoStrings.T("快捷搜索", "Quick Search"),
                DemoStrings.T("搜索页面与快捷操作", "Search pages & commands"),
                spotlightRecorder),
            0,
            0);
        recorderGrid.Add(
            MakeRecorderCard(
                DemoStrings.T("构建项目", "Build Project"),
                DemoStrings.T("编译所有支持版本", "Compile all target frameworks"),
                buildRecorder),
            0,
            1);
        recorderGrid.Add(
            MakeRecorderCard(
                DemoStrings.T("切换神奇效果", "Toggle Genie Effect"),
                DemoStrings.T("快速开启或关闭窗口动画", "Turn minimize animation on/off"),
                genieRecorder),
            0,
            2);

        body.AddRange(
            editorToolbar,
            codeEditor,
            editorStatusLabel,
            new MacDivider(),
            recorderHeader,
            recorderGrid,
            recorderReadout);

        return new MacCard(
            DemoStrings.T("代码编辑器与快捷键录制（MacCodeEditor · MacKeyRecorder）", "Code Editor & Shortcut Recorder"),
            DemoStrings.T(
                "支持多种语言高亮、搜索定位、括号匹配，以及自定义键盘快捷键录制",
                "Multi-language syntax highlighting, live search highlights, bracket matching, and shortcut capture"))
        {
            Content = body
        };
    }

    // =========================================================================
    // Section 3: Xcode Property Grid (MacPropertyGrid) + SVG Vector Studio (MacSvgIcon)
    // =========================================================================
    private static MacElement BuildPropertyGridAndSvgStudioCard(DemoContext ctx)
    {
        var curatedPresets = new string[]
        {
            nameof(MacSvgPresets.Sparkles),
            nameof(MacSvgPresets.Command),
            nameof(MacSvgPresets.Layers),
            nameof(MacSvgPresets.Cpu),
            nameof(MacSvgPresets.Globe),
            nameof(MacSvgPresets.Shield),
            nameof(MacSvgPresets.Terminal),
            nameof(MacSvgPresets.Code),
            nameof(MacSvgPresets.Palette),
            nameof(MacSvgPresets.Bolt),
            nameof(MacSvgPresets.Compass),
            nameof(MacSvgPresets.Rocket)
        };

        string activePreset = nameof(MacSvgPresets.Sparkles);
        float activeSize = 56f;
        float activeStrokeWidth = 1.8f;
        float activeRotation = 0f;
        bool activeStrokeMode = true;
        MacColor activeTint = MacColor.FromHex("#007AFF");
        string activeCaption = DemoStrings.T("矢量图标", "Vector Icon");

        var heroSvg = new MacSvgIcon(activePreset, activeSize)
        {
            UseStrokeMode = activeStrokeMode,
            StrokeColor = activeTint,
            FillColor = null,
            StrokeWidth = activeStrokeWidth,
            RotationDegrees = activeRotation
        };

        var heroStage = new SvgHeroStage(heroSvg)
        {
            AccentGlow = activeTint
        };

        var heroTitleLabel = new MacLabel(activeCaption, MacTypographyRole.Headline)
        {
            TextAlignment = MacTextAlignment.Center
        };

        var heroSpecLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            TextAlignment = MacTextAlignment.Center
        };

        var presetTiles = new List<SvgPresetTile>(curatedPresets.Length);

        void ApplyHeroSvgState()
        {
            heroSvg.PathData = null;
            heroSvg.PresetName = activePreset;
            heroSvg.IconSize = activeSize;
            heroSvg.StrokeWidth = activeStrokeWidth;
            heroSvg.RotationDegrees = activeRotation;

            if (activeStrokeMode)
            {
                heroSvg.UseStrokeMode = true;
                heroSvg.StrokeColor = activeTint;
                heroSvg.FillColor = null;
            }
            else
            {
                heroSvg.UseStrokeMode = false;
                heroSvg.FillColor = activeTint;
                heroSvg.StrokeColor = null;
            }

            heroStage.AccentGlow = activeTint;
            heroStage.InvalidateMeasure();
            heroStage.InvalidateVisual();

            heroTitleLabel.Text = string.IsNullOrWhiteSpace(activeCaption) ? activePreset : activeCaption;
            string modeTag = activeStrokeMode
                ? DemoStrings.T("描边", "Stroke")
                : DemoStrings.T("实心", "Solid");
            heroSpecLabel.Text = string.Format(
                CultureInfo.InvariantCulture,
                "{0} · {1:0}pt · {2:0.0}px · {3:0}° · {4} · {5}",
                activePreset,
                activeSize,
                activeStrokeWidth,
                activeRotation,
                modeTag,
                activeTint.ToHex(includeAlpha: false));

            for (int i = 0; i < presetTiles.Count; i++)
            {
                presetTiles[i].IsSelected = string.Equals(
                    presetTiles[i].PresetName,
                    activePreset,
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        // --- Left: MacPropertyGrid featuring ALL 7 MacPropertyKind types ---
        string catAsset = DemoStrings.T("图标信息", "Icon Info");
        string catGeometry = DemoStrings.T("尺寸与旋转", "Size & Transform");
        string catAppearance = DemoStrings.T("颜色与样式", "Style & Color");

        var presetProp = new MacPropertyItem(
            key: "preset",
            displayName: DemoStrings.T("内置图标", "Icon Preset"),
            category: catAsset,
            kind: MacPropertyKind.Choice,
            value: activePreset,
            description: DemoStrings.T(
                "点击右侧选项，在 12 个内置矢量图标之间循环切换。",
                "Click the choice pill to cycle through 12 built-in vector icons."),
            choices: curatedPresets);

        var labelProp = new MacPropertyItem(
            key: "label",
            displayName: DemoStrings.T("显示名称", "Title"),
            category: catAsset,
            kind: MacPropertyKind.Text,
            value: activeCaption,
            description: DemoStrings.T(
                "直接点击修改右侧预览卡片的标题，按回车确认。",
                "Click to edit the preview card title inline and press Enter."));

        var viewBoxProp = new MacPropertyItem(
            key: "viewbox",
            displayName: DemoStrings.T("画布尺寸", "Canvas Size"),
            category: catAsset,
            kind: MacPropertyKind.ReadOnly,
            value: "24 × 24",
            description: DemoStrings.T(
                "标准 24×24 矢量画布，放大到任意尺寸依然清晰锐利。",
                "Standard 24×24 vector canvas that stays crisp at any scale."),
            isReadOnly: true);

        var sizeProp = new MacPropertyItem(
            key: "size",
            displayName: DemoStrings.T("图标大小", "Icon Size"),
            category: catGeometry,
            kind: MacPropertyKind.Slider,
            value: activeSize,
            description: DemoStrings.T(
                "拖动滑块在 24–72 pt 之间调整图标大小。",
                "Drag the slider from 24 to 72 pt to resize the icon."),
            minValue: 24f,
            maxValue: 72f,
            step: 2f,
            unit: "pt");

        var strokeWidthProp = new MacPropertyItem(
            key: "strokeWidth",
            displayName: DemoStrings.T("线条粗细", "Line Width"),
            category: catGeometry,
            kind: MacPropertyKind.Number,
            value: activeStrokeWidth,
            description: DemoStrings.T(
                "微调描边线条的粗细（1.0–4.0 px）。",
                "Adjust the outline stroke thickness between 1.0 and 4.0 px."),
            minValue: 1.0f,
            maxValue: 4.0f,
            step: 0.2f,
            unit: "px");

        var rotationProp = new MacPropertyItem(
            key: "rotation",
            displayName: DemoStrings.T("旋转角度", "Rotation"),
            category: catGeometry,
            kind: MacPropertyKind.Slider,
            value: activeRotation,
            description: DemoStrings.T(
                "在 0°–360° 之间自由旋转图标方向。",
                "Rotate the icon clockwise from 0° to 360°."),
            minValue: 0f,
            maxValue: 360f,
            step: 5f,
            unit: "°");

        var strokeModeProp = new MacPropertyItem(
            key: "strokeMode",
            displayName: DemoStrings.T("线条描边样式", "Outline Style"),
            category: catAppearance,
            kind: MacPropertyKind.Toggle,
            value: activeStrokeMode,
            description: DemoStrings.T(
                "开启后显示清爽的线条轮廓，关闭则显示实心填充。",
                "Show crisp outline strokes when on, or a solid filled icon when off."));

        var tintProp = new MacPropertyItem(
            key: "tint",
            displayName: DemoStrings.T("图标颜色", "Icon Color"),
            category: catAppearance,
            kind: MacPropertyKind.Color,
            value: activeTint,
            description: DemoStrings.T(
                "点击色块切换不同的系统强调色。",
                "Click the color swatch to switch tint colors."));

        var propertyGrid = new MacPropertyGrid
        {
            Height = 320f,
            ShowSearchBox = true,
            ShowDescriptionFooter = true,
            LabelColumnRatio = 0.43f
        };

        propertyGrid
            .AddItem(presetProp)
            .AddItem(sizeProp)
            .AddItem(strokeWidthProp)
            .AddItem(rotationProp)
            .AddItem(strokeModeProp)
            .AddItem(tintProp)
            .AddItem(labelProp)
            .AddItem(viewBoxProp);

        propertyGrid.SelectedProperty = presetProp;

        bool syncingGrid = false;
        propertyGrid.PropertyValueChanged += (item, value) =>
        {
            if (syncingGrid) return;

            switch (item.Key)
            {
                case "preset":
                    if (value is string preset && MacSvgPresets.TryGet(preset, out _))
                        activePreset = preset;
                    break;

                case "size":
                    activeSize = MathHelper.Clamp(ToFloat(value, activeSize), 24f, 72f);
                    break;

                case "strokeWidth":
                    activeStrokeWidth = MathHelper.Clamp(ToFloat(value, activeStrokeWidth), 1f, 4f);
                    break;

                case "rotation":
                    activeRotation = MathHelper.Clamp(ToFloat(value, activeRotation), 0f, 360f);
                    break;

                case "strokeMode":
                    if (value is bool b)
                        activeStrokeMode = b;
                    break;

                case "tint":
                    if (value is MacColor col)
                        activeTint = col;
                    break;

                case "label":
                    activeCaption = value?.ToString() ?? string.Empty;
                    break;
            }

            ApplyHeroSvgState();
        };

        // --- Right: Hero SVG Card + Curated MacSvgPresets Gallery ---
        var heroCardStack = new MacStackPanel(MacOrientation.Vertical, 6f)
            .AddRange(heroStage, heroTitleLabel, heroSpecLabel);

        var heroCard = new ThemedSurfaceBox(heroCardStack, cornerRadius: 11f, useSubtleTint: true)
        {
            Padding = new MacThickness(14f, 12f)
        };

        var galleryHeader = new MacLabel(
            DemoStrings.T("内置图标库（点击即可切换预览）", "Icon Library (Click to preview)"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        var galleryWrap = new MacWrapPanel(MacOrientation.Horizontal, 7f, 7f);
        for (int i = 0; i < curatedPresets.Length; i++)
        {
            string presetName = curatedPresets[i];
            var tile = new SvgPresetTile(presetName)
            {
                IsSelected = string.Equals(presetName, activePreset, StringComparison.OrdinalIgnoreCase)
            };
            tile.Clicked += () =>
            {
                activePreset = presetName;
                syncingGrid = true;
                try
                {
                    propertyGrid.SetPropertyValue("preset", presetName);
                }
                finally
                {
                    syncingGrid = false;
                }
                ApplyHeroSvgState();
                ctx.ToastManager.Show(
                    DemoStrings.F("已切换图标：{0}", "Switched icon: {0}", presetName),
                    MacAlertSeverity.Info,
                    1.6);
            };
            presetTiles.Add(tile);
            galleryWrap.Add(tile);
        }

        ApplyHeroSvgState();

        var rightCol = new MacStackPanel(MacOrientation.Vertical, 10f)
            .AddRange(heroCard, galleryHeader, galleryWrap);

        return new MacCard(
            DemoStrings.T("属性面板与矢量图标（MacPropertyGrid · MacSvgIcon）", "Property Inspector & Vector Icons"),
            DemoStrings.T(
                "在左侧调整图标的样式、大小、颜色和角度，右侧实时预览变化",
                "Edit icon style, size, color, and rotation on the left with instant preview on the right"))
        {
            Content = DemoChrome.CreateWeightedTwoColumnGrid(propertyGrid, rightCol, 1.15f, 1.0f, 18f)
        };
    }

    // =========================================================================
    // Section 4: Finder Miller Columns (MacColumnView) & Multi-Level Cascader (MacCascader)
    // =========================================================================
    private static MacElement BuildCascaderAndColumnViewCard(DemoContext ctx)
    {
        var body = new MacStackPanel(MacOrientation.Vertical, 14f);

        // --- Part A: Dual Interactive MacCascader Pickers ---
        var regionCascader = new MacCascader(
            DemoStrings.T("请选择地区...", "Select region..."),
            ControlSize.Regular)
        {
            IsSearchable = true,
            AllowClear = true,
            ExpandOnHover = false
        };

        var cnNode = new MacCascaderNode("cn", DemoStrings.T("中国", "China"), MacIconGlyph.Overview)
            .AddChild(new MacCascaderNode("sh", DemoStrings.T("上海", "Shanghai"), MacIconGlyph.Folder)
                .AddChild("pudong", DemoStrings.T("浦东新区", "Pudong"), MacIconGlyph.Sparkles)
                .AddChild("xuhui", DemoStrings.T("徐汇区", "Xuhui"), MacIconGlyph.Layers)
                .AddChild("jingan", DemoStrings.T("静安区", "Jing'an"), MacIconGlyph.Palette))
            .AddChild(new MacCascaderNode("bj", DemoStrings.T("北京", "Beijing"), MacIconGlyph.Folder)
                .AddChild("haidian", DemoStrings.T("海淀区", "Haidian"), MacIconGlyph.Sliders)
                .AddChild("chaoyang", DemoStrings.T("朝阳区", "Chaoyang"), MacIconGlyph.Settings))
            .AddChild(new MacCascaderNode("gd", DemoStrings.T("广东", "Guangdong"), MacIconGlyph.Folder)
                .AddChild("nanshan", DemoStrings.T("深圳 · 南山区", "Shenzhen · Nanshan"), MacIconGlyph.Sparkles)
                .AddChild("tianhe", DemoStrings.T("广州 · 天河区", "Guangzhou · Tianhe"), MacIconGlyph.Check));

        var usNode = new MacCascaderNode("us", DemoStrings.T("美国", "United States"), MacIconGlyph.Overview)
            .AddChild(new MacCascaderNode("ca", DemoStrings.T("加利福尼亚", "California"), MacIconGlyph.Folder)
                .AddChild("cupertino", DemoStrings.T("库比蒂诺", "Cupertino"), MacIconGlyph.Sparkles)
                .AddChild("sf", DemoStrings.T("旧金山", "San Francisco"), MacIconGlyph.Palette))
            .AddChild(new MacCascaderNode("wa", DemoStrings.T("华盛顿州", "Washington"), MacIconGlyph.Folder)
                .AddChild("seattle", DemoStrings.T("西雅图", "Seattle"), MacIconGlyph.Layers));

        var jpNode = new MacCascaderNode("jp", DemoStrings.T("日本", "Japan"), MacIconGlyph.Overview)
            .AddChild(new MacCascaderNode("tokyo", DemoStrings.T("东京", "Tokyo"), MacIconGlyph.Folder)
                .AddChild("shibuya", DemoStrings.T("涩谷区", "Shibuya"), MacIconGlyph.Sparkles)
                .AddChild("minato", DemoStrings.T("港区", "Minato"), MacIconGlyph.Shield));

        regionCascader.AddOptions(new[] { cnNode, usNode, jpNode });
        regionCascader.SelectByValues(new[] { "cn", "sh", "pudong" });

        var archCascader = new MacCascader(
            DemoStrings.T("请选择功能模块...", "Select module..."),
            ControlSize.Regular)
        {
            ExpandOnHover = true,
            IsSearchable = false,
            AllowClear = true
        };

        var coreModule = new MacCascaderNode("core", "MacUI.Sharp", MacIconGlyph.Layers)
            .AddChild(new MacCascaderNode("controls", "Controls", MacIconGlyph.Folder)
                .AddChild("workspace", "Workspace", MacIconGlyph.Overview)
                .AddChild("input", "Input", MacIconGlyph.Sliders)
                .AddChild("display", "Display", MacIconGlyph.Palette)
                .AddChild("selectors", "Selectors", MacIconGlyph.Search))
            .AddChild(new MacCascaderNode("layout", "Layout", MacIconGlyph.Folder)
                .AddChild("splitview", "MacSplitView", MacIconGlyph.Layers)
                .AddChild("scrollviewer", "MacScrollViewer", MacIconGlyph.Sliders))
            .AddChild(new MacCascaderNode("abstractions", "Abstractions", MacIconGlyph.Folder)
                .AddChild("genie", "MacGenieMeshCalculator", MacIconGlyph.Sparkles)
                .AddChild("canvas", "IMacCanvas", MacIconGlyph.Palette));

        var skiaModule = new MacCascaderNode("skia", "MacUI.Sharp.Skia", MacIconGlyph.Palette)
            .AddChild(new MacCascaderNode("rendering", "Rendering", MacIconGlyph.Folder)
                .AddChild("skcanvas", "SkiaMacCanvas", MacIconGlyph.Sparkles)
                .AddChild("skblur", "LiquidGlassBlur", MacIconGlyph.Layers));

        var platformModule = new MacCascaderNode("platform", "MacUI.Sharp.Platform", MacIconGlyph.Shield)
            .AddChild(new MacCascaderNode("hosts", "Hosts", MacIconGlyph.Folder)
                .AddChild("win32", "Win32WindowHost", MacIconGlyph.Settings)
                .AddChild("tray", "MacTrayIcon", MacIconGlyph.Bell)
                .AddChild("x11", "LinuxX11Host", MacIconGlyph.Shield));

        archCascader.AddOptions(new[] { coreModule, skiaModule, platformModule });
        archCascader.SelectByValues(new[] { "core", "controls", "workspace" });

        var cascaderReadout = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void RefreshCascaderReadout()
        {
            string rText = string.IsNullOrEmpty(regionCascader.DisplayText)
                ? DemoStrings.T("未选择", "None")
                : regionCascader.DisplayText;
            string aText = string.IsNullOrEmpty(archCascader.DisplayText)
                ? DemoStrings.T("未选择", "None")
                : archCascader.DisplayText;

            cascaderReadout.Text = DemoStrings.F(
                "当前已选 · 地区：{0}   |   模块：{1}",
                "Selected · Region: {0}   |   Module: {1}",
                rText,
                aText);
        }

        regionCascader.SelectionChanged += _ => RefreshCascaderReadout();
        archCascader.SelectionChanged += _ => RefreshCascaderReadout();
        RefreshCascaderReadout();

        var regionCol = new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
            new MacLabel(
                DemoStrings.T("地区多级选择（支持搜索）", "Region Picker (Searchable)"),
                MacTypographyRole.Caption1)
            { FontWeight = MacFontWeight.SemiBold },
            regionCascader);

        var archCol = new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
            new MacLabel(
                DemoStrings.T("模块多级选择（悬停自动展开）", "Module Picker (Expand on Hover)"),
                MacTypographyRole.Caption1)
            { FontWeight = MacFontWeight.SemiBold },
            archCascader);

        var cascaderRow = DemoChrome.CreateTwoColumnGrid(regionCol, archCol, 14f);
        var cascaderBar = new ThemedSurfaceBox(cascaderReadout, cornerRadius: 8f, useSubtleTint: true)
        {
            Padding = new MacThickness(12f, 8f)
        };

        // --- Part B: Finder Miller Columns (MacColumnView) ---
        var columnView = new MacColumnView
        {
            Height = 250f,
            ColumnWidth = 166f,
            PreviewColumnWidth = 224f,
            RowHeight = 27f,
            ShowPreviewColumn = true
        };

        string kKind = DemoStrings.T("类型", "Kind");
        string kSize = DemoStrings.T("大小", "Size");
        string kTfms = DemoStrings.T("支持版本", "Frameworks");
        string kModified = DemoStrings.T("修改日期", "Modified");

        var srcFolder = new MacColumnItem("src", "src", DemoStrings.T("源码目录", "Source Code"), MacIconGlyph.Folder, isFolder: true)
            .AddChild(new MacColumnItem("core", "MacUI.Sharp", DemoStrings.T("核心控件库", "Core UI Library"), MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("code-editor", "MacCodeEditor.cs", DemoStrings.T("C# 源码", "C# Source"), MacIconGlyph.Sparkles, isFolder: false, accentTag: MacColor.FromHex("#007AFF"))
                    .WithMetadata(kKind, DemoStrings.T("代码编辑器", "Code Editor"))
                    .WithMetadata(kSize, "94 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("prop-grid", "MacPropertyGrid.cs", DemoStrings.T("C# 源码", "C# Source"), MacIconGlyph.Sliders, isFolder: false, accentTag: MacColor.FromHex("#AF52DE"))
                    .WithMetadata(kKind, DemoStrings.T("属性检查面板", "Property Inspector"))
                    .WithMetadata(kSize, "68 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("svg-icon", "MacSvgIcon.cs", DemoStrings.T("C# 源码", "C# Source"), MacIconGlyph.Palette, isFolder: false, accentTag: MacColor.FromHex("#FF2D55"))
                    .WithMetadata(kKind, DemoStrings.T("矢量图标控件", "Vector Icon Control"))
                    .WithMetadata(kSize, "36 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("transitions", "WindowTransitions.cs", DemoStrings.T("C# 源码", "C# Source"), MacIconGlyph.Layers, isFolder: false, accentTag: MacColor.FromHex("#34C759"))
                    .WithMetadata(kKind, DemoStrings.T("窗口最小化动画", "Window Minimize Effects"))
                    .WithMetadata(kSize, "19 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13")))
            .AddChild(new MacColumnItem("skia", "MacUI.Sharp.Skia", DemoStrings.T("Skia 图形绘制", "Skia Graphics"), MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("sk-canvas", "SkiaMacCanvas.cs", "SkiaSharp 3", MacIconGlyph.Palette, isFolder: false, accentTag: MacColor.FromHex("#FF9500"))
                    .WithMetadata(kKind, DemoStrings.T("图形绘制画布", "Graphics Canvas"))
                    .WithMetadata(kSize, "42 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-12"))
                .AddChild(new MacColumnItem("sk-genie", "SkiaGenieOverlay.cs", DemoStrings.T("动画", "Animation"), MacIconGlyph.Sparkles, isFolder: false, accentTag: MacColor.FromHex("#AF52DE"))
                    .WithMetadata(kKind, DemoStrings.T("曲线动画绘制", "Curved Animation Layer"))
                    .WithMetadata(kSize, "24 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13")))
            .AddChild(new MacColumnItem("platform", "MacUI.Sharp.Platform", DemoStrings.T("系统窗口支持", "Platform Support"), MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("tray-host", "Win32TrayIcon.cs", "Win32 API", MacIconGlyph.Bell, isFolder: false, accentTag: MacColor.FromHex("#007AFF"))
                    .WithMetadata(kKind, DemoStrings.T("系统托盘与通知", "System Tray & Notices"))
                    .WithMetadata(kSize, "18 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("x11-host", "LinuxX11Window.cs", "X11 / EGL", MacIconGlyph.Shield, isFolder: false, accentTag: MacColor.FromHex("#5AC8FA"))
                    .WithMetadata(kKind, DemoStrings.T("Linux 桌面窗口", "Linux Desktop Window"))
                    .WithMetadata(kSize, "31 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-12")));

        var samplesFolder = new MacColumnItem("samples", "samples", DemoStrings.T("示例应用", "Demo Apps"), MacIconGlyph.Folder, isFolder: true)
            .AddChild(new MacColumnItem("demo", "MacUI.Sharp.Demo", DemoStrings.T("14 页示例应用", "14-Page Demo App"), MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("pro-page", "ProStudioPage.cs", DemoStrings.T("第 14 页", "Page 14"), MacIconGlyph.Sparkles, isFolder: false, accentTag: MacColor.FromHex("#AF52DE"))
                    .WithMetadata(kKind, DemoStrings.T("进阶控件与实验功能", "Pro & Experimental"))
                    .WithMetadata(kSize, "34 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("shell", "ShowcaseWindowFactory.cs", DemoStrings.T("示例主壳", "Demo Shell"), MacIconGlyph.Overview, isFolder: false, accentTag: MacColor.FromHex("#007AFF"))
                    .WithMetadata(kKind, DemoStrings.T("示例主窗口", "Main Demo Window"))
                    .WithMetadata(kSize, "54 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13")));

        var testsFolder = new MacColumnItem("tests", "tests", DemoStrings.T("自动化测试", "Unit Tests"), MacIconGlyph.Folder, isFolder: true)
            .AddChild(new MacColumnItem("unit-tests", "MacUI.Sharp.Tests", "xUnit", MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("genie-tests", "GenieMeshCalculatorTests.cs", DemoStrings.T("xUnit 测试集", "xUnit Suite"), MacIconGlyph.Check, isFolder: false, accentTag: MacColor.FromHex("#34C759"))
                    .WithMetadata(kKind, DemoStrings.T("动画计算测试", "Animation Math Tests"))
                    .WithMetadata(kSize, "16 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("ctrl-tests", "ProControlsTests.cs", DemoStrings.T("xUnit 测试集", "xUnit Suite"), MacIconGlyph.Check, isFolder: false, accentTag: MacColor.FromHex("#34C759"))
                    .WithMetadata(kKind, DemoStrings.T("控件交互测试", "Control Tests"))
                    .WithMetadata(kSize, "62 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13")));

        columnView.AddRootItems(new[] { srcFolder, samplesFolder, testsFolder });
        columnView.SelectByIds(new[] { "src", "core", "code-editor" });

        var finderPathLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        void RefreshFinderPath(IReadOnlyList<MacColumnItem> path)
        {
            if (path.Count == 0)
            {
                finderPathLabel.Text = DemoStrings.T("当前路径：/", "Path: /");
                return;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < path.Count; i++)
            {
                if (i > 0) sb.Append(" / ");
                sb.Append(path[i].Title);
            }

            finderPathLabel.Text = DemoStrings.F("当前路径：{0}", "Path: {0}", sb.ToString());
        }

        RefreshFinderPath(columnView.SelectedPath);

        columnView.SelectionChanged += RefreshFinderPath;
        columnView.ItemActivated += item =>
            ctx.ToastManager.Success(DemoStrings.F("已打开文件：{0}", "Opened file: {0}", item.Title), 2.0);

        var previewToggle = new MacSwitch(
            true,
            DemoStrings.T("显示右侧详情栏", "Show Preview Pane"),
            ControlSize.Small);
        previewToggle.SnapAnimation();
        previewToggle.Toggled += show => columnView.ShowPreviewColumn = show;

        var finderHeader = new MacGrid { ColumnSpacing = 12f };
        finderHeader.Columns.Add(MacGridLength.Star(1f));
        finderHeader.Columns.Add(MacGridLength.Auto);
        finderHeader.Rows.Add(MacGridLength.Auto);
        finderHeader.Add(finderPathLabel, 0, 0);
        finderHeader.Add(previewToggle, 0, 1);

        body.AddRange(
            cascaderRow,
            cascaderBar,
            new MacDivider(),
            finderHeader,
            columnView);

        return new MacCard(
            DemoStrings.T("多级选择器与多栏浏览器（MacCascader · MacColumnView）", "Multi-Level Picker & Column Browser"),
            DemoStrings.T(
                "支持搜索和悬停展开的多级下拉，以及类似访达（Finder）的多栏文件浏览",
                "Searchable & hover-expanding dropdowns paired with a Finder-style column browser"))
        {
            Content = body
        };
    }

    // =========================================================================
    // Section 5: MacSplitView + Bidirectional MacScrollViewer + Horizontal MacScrollBar + MacStatusBar
    // =========================================================================
    private static MacElement BuildSplitWorkspaceAndStatusBarCard(DemoContext ctx)
    {
        var body = new MacStackPanel(MacOrientation.Vertical, 10f);

        // --- Trailing Pane: Header + Bidirectional Smooth MacScrollViewer hosting 680x340 Blueprint Grid ---
        var detailTitle = new MacLabel(
            DemoStrings.T("窗口动画结构图", "Animation Layout Canvas"),
            MacTypographyRole.Callout)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        var scrollCoordChip = new DemoChrome.StatusChip("X: 0  Y: 0", highlight: true);

        var blueprintCanvas = new BlueprintCanvasBox
        {
            ActiveTitle = DemoStrings.T("窗口动画结构图", "Animation Layout Canvas"),
            ZoomPercent = 100
        };

        var blueprintScroll = new MacScrollViewer
        {
            Height = 172f,
            HorizontalScrollEnabled = true,
            VerticalScrollEnabled = true,
            SmoothScrolling = true,
            ShowScrollBar = true,
            ShowHorizontalScrollBar = true,
            Content = blueprintCanvas
        };

        var coordHolder = new MacStackPanel(MacOrientation.Horizontal, 0f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(scrollCoordChip);

        var detailHeader = new MacGrid { ColumnSpacing = 8f }.WithPadding(10f, 6f);
        detailHeader.Columns.Add(MacGridLength.Star(1f));
        detailHeader.Columns.Add(MacGridLength.Auto);
        detailHeader.Rows.Add(MacGridLength.Auto);
        detailHeader.Add(detailTitle, 0, 0);
        detailHeader.Add(coordHolder, 0, 1);

        var trailingPane = new MacStackPanel(MacOrientation.Vertical, 0f)
            .AddRange(detailHeader, new MacDivider(), blueprintScroll);

        // --- Middle Pane: Workspace Items List ---
        var middleList = new MacListView
        {
            RowHeight = 36f,
            ShowAlternatingRows = true
        };
        middleList
            .AddItem(new MacListItem("genie", DemoStrings.T("神奇最小化动画", "Genie Animation"), DemoStrings.T("柔和曲线收起与展开", "Smooth curved minimize"), "360ms", MacIconGlyph.Sparkles))
            .AddItem(new MacListItem("glass", DemoStrings.T("液态玻璃外观", "Liquid Glass"), DemoStrings.T("背景模糊与柔和亮边", "Soft blur & crisp rim"), "26.0", MacIconGlyph.Layers))
            .AddItem(new MacListItem("scroll", DemoStrings.T("横纵平滑滚动", "Smooth XY Scroll"), DemoStrings.T("支持横向与纵向拖曳", "Horizontal & vertical"), DemoStrings.T("流畅", "Smooth"), MacIconGlyph.Sliders))
            .AddItem(new MacListItem("net48", DemoStrings.T("多版本兼容", ".NET Support"), "net48 – net11.0", DemoStrings.T("0 警告", "0 warn"), MacIconGlyph.Check));
        middleList.SelectedIndex = 0;

        middleList.SelectionChanged += item =>
        {
            if (item == null) return;
            detailTitle.Text = item.Title;
            blueprintCanvas.ActiveTitle = item.Title;
        };

        var middlePane = new MacStackPanel(MacOrientation.Vertical, 4f)
            .WithPadding(6f, 6f)
            .AddRange(
                new MacLabel(DemoStrings.T("项目列表", "ITEMS"), MacTypographyRole.Caption2)
                {
                    IsSecondary = true,
                    FontWeight = MacFontWeight.SemiBold
                }.WithPadding(6f, 2f),
                middleList);

        // --- Leading Pane: Compact Folder Navigation ---
        var folderList = new MacListView
        {
            RowHeight = 30f,
            ShowAlternatingRows = false
        };
        folderList
            .AddItem(new MacListItem("inbox", DemoStrings.T("收件箱", "Inbox"), null, "4", MacIconGlyph.Overview))
            .AddItem(new MacListItem("workspace", DemoStrings.T("示例项目", "Projects"), null, "12", MacIconGlyph.Folder))
            .AddItem(new MacListItem("shaders", DemoStrings.T("外观样式", "Themes"), null, "3", MacIconGlyph.Palette))
            .AddItem(new MacListItem("archive", DemoStrings.T("已归档", "Archive"), null, "8", MacIconGlyph.Shield));
        folderList.SelectedIndex = 1;

        var leadingPane = new MacStackPanel(MacOrientation.Vertical, 4f)
            .WithPadding(6f, 6f)
            .AddRange(
                new MacLabel(DemoStrings.T("收藏夹", "FAVORITES"), MacTypographyRole.Caption2)
                {
                    IsSecondary = true,
                    FontWeight = MacFontWeight.SemiBold
                }.WithPadding(6f, 2f),
                folderList);

        // --- MacSplitView (3-Pane Collapsible) ---
        var splitView = new MacSplitView(MacOrientation.Horizontal)
        {
            Height = 210f,
            LeadingWidth = 160f,
            MinLeadingWidth = 115f,
            MaxLeadingWidth = 230f,
            MiddleWidth = 196f,
            MinMiddleWidth = 140f,
            MaxMiddleWidth = 270f,
            MinTrailingWidth = 220f,
            LeadingPane = new ThemedSurfaceBox(leadingPane, cornerRadius: 0f, useSubtleTint: true, drawBorder: false) { ClipToBounds = true },
            MiddlePane = new ThemedSurfaceBox(middlePane, cornerRadius: 0f, useSubtleTint: false, drawBorder: false) { ClipToBounds = true },
            TrailingPane = new ThemedSurfaceBox(trailingPane, cornerRadius: 0f, useSubtleTint: false, drawBorder: false) { ClipToBounds = true }
        };

        // --- Full-Width Docked MacStatusBar ---
        var statusBar = new MacStatusBar
        {
            ShowZoomControl = true,
            MinZoomPercent = 50,
            MaxZoomPercent = 200,
            ZoomStep = 25,
            ZoomPercent = 100,
            IsBusy = false,
            ActivityText = DemoStrings.T("正在处理任务...", "Working...")
        };

        statusBar
            .AddLeftItem(
                "branch",
                "main",
                MacIconGlyph.Layers,
                statusDotColor: MacColor.FromHex("#34C759"),
                onClick: () => ctx.ToastManager.Show(DemoStrings.T("当前分支：main（暂无未提交修改）", "Branch: main (clean working tree)"), MacAlertSeverity.Info, 2.0),
                tooltip: DemoStrings.T("当前 Git 分支", "Active Git branch"))
            .AddLeftItem(
                "diag",
                DemoStrings.T("0 警告 · 0 错误", "0 Warnings · 0 Errors"),
                MacIconGlyph.Check,
                onClick: () => ctx.ToastManager.Success(DemoStrings.T("5 个 .NET 版本均已通过检查，没有警告或错误。", "All 5 .NET targets passed with 0 warnings."), 2.2))
            .AddCenterItem(
                "controls",
                DemoStrings.T("MacUI.Sharp · 125 个控件", "MacUI.Sharp · 125 Controls"),
                MacIconGlyph.Sparkles)
            .AddRightItem(
                "encoding",
                "UTF-8",
                onClick: () => ctx.ToastManager.Show(DemoStrings.T("文件编码：UTF-8", "File Encoding: UTF-8"), MacAlertSeverity.Info, 1.8))
            .AddRightItem(
                "eol",
                "LF",
                onClick: () => ctx.ToastManager.Show(DemoStrings.T("换行格式：LF (Unix/macOS)", "Line Endings: LF (Unix/macOS)"), MacAlertSeverity.Info, 1.8));

        folderList.SelectionChanged += folder =>
        {
            if (folder == null) return;
            statusBar.UpdateItemText(
                "controls",
                DemoStrings.F("MacUI.Sharp · {0} · 125 个控件", "MacUI.Sharp · {0} · 125 Controls", folder.Title));
        };

        // --- Top Workspace Toolbar ---
        var toggleLeadingBtn = new MacPushButton(
            DemoStrings.T("收起/展开左栏", "Toggle Left Pane"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Overview
        };
        toggleLeadingBtn.Clicked += () => splitView.ToggleLeading();

        var toggleMiddleBtn = new MacPushButton(
            DemoStrings.T("收起/展开中栏", "Toggle Middle Pane"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Layers
        };
        toggleMiddleBtn.Clicked += () => splitView.ToggleMiddle();

        var busySwitch = new MacSwitch(
            false,
            DemoStrings.T("显示加载中状态", "Show Busy State"),
            ControlSize.Small);
        busySwitch.SnapAnimation();
        busySwitch.Toggled += busy => statusBar.IsBusy = busy;

        var paneSizesChip = new DemoChrome.StatusChip("160 · 196 · 480 px", highlight: false);
        splitView.PaneSizesChanged += (l, m, t) =>
            paneSizesChip.Text = string.Format(
                CultureInfo.InvariantCulture,
                "{0:0} · {1:0} · {2:0} px",
                l,
                m,
                t);

        var workspaceToolbar = new MacWrapPanel(MacOrientation.Horizontal, 8f, 6f)
            .AddRange(toggleLeadingBtn, toggleMiddleBtn, busySwitch, paneSizesChip);

        // Unified SplitView + Docked StatusBar frame
        var workspaceContainer = new MacStackPanel(MacOrientation.Vertical, 0f)
            .AddRange(splitView, statusBar);

        var workspaceFrame = new ThemedSurfaceBox(workspaceContainer, cornerRadius: 10f, useSubtleTint: false)
        {
            ClipToBounds = true
        };

        // --- Standalone Horizontal MacScrollBar synced with Pan & StatusBar Zoom ---
        const float StandaloneViewport = 240f;
        const float StandaloneExtent = 680f;

        var standaloneHorizontalBar = new MacScrollBar
        {
            Orientation = MacOrientation.Horizontal,
            AutoHide = false,
            ViewportSize = StandaloneViewport,
            ExtentSize = StandaloneExtent,
            Offset = 0f,
            Height = 12f
        };

        var panZoomLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        void RefreshPanZoomLabel(float panX, float panY, int zoomPct)
        {
            scrollCoordChip.Text = string.Format(
                CultureInfo.InvariantCulture,
                "X: {0:0}  Y: {1:0}",
                panX,
                panY);

            panZoomLabel.Text = DemoStrings.F(
                "底部水平滚动条 · 横向位置：{0:0} px · 画布缩放：{1}%",
                "Horizontal ScrollBar · Scroll X: {0:0} px · Zoom: {1}%",
                panX,
                zoomPct);
        }

        bool syncingPan = false;

        standaloneHorizontalBar.OffsetChanged += barOffset =>
        {
            if (syncingPan) return;
            syncingPan = true;
            try
            {
                float ratio = standaloneHorizontalBar.MaxOffset > 0.5f
                    ? MathHelper.Clamp(barOffset / standaloneHorizontalBar.MaxOffset, 0f, 1f)
                    : 0f;
                if (blueprintScroll.MaxScrollOffsetX > 0.5f)
                    blueprintScroll.ScrollTo(ratio * blueprintScroll.MaxScrollOffsetX, blueprintScroll.ScrollOffsetY);

                RefreshPanZoomLabel(blueprintScroll.ScrollOffsetX, blueprintScroll.ScrollOffsetY, statusBar.ZoomPercent);
            }
            finally
            {
                syncingPan = false;
            }
        };

        blueprintScroll.ScrollOffsetChanged += (ox, oy) =>
        {
            if (!syncingPan)
            {
                syncingPan = true;
                try
                {
                    if (blueprintScroll.MaxScrollOffsetX > 0.5f)
                    {
                        float ratio = MathHelper.Clamp(ox / blueprintScroll.MaxScrollOffsetX, 0f, 1f);
                        standaloneHorizontalBar.Offset = ratio * standaloneHorizontalBar.MaxOffset;
                    }
                }
                finally
                {
                    syncingPan = false;
                }
            }

            RefreshPanZoomLabel(ox, oy, statusBar.ZoomPercent);
        };

        statusBar.ZoomChanged += zoomPct =>
        {
            blueprintCanvas.ZoomPercent = zoomPct;
            RefreshPanZoomLabel(blueprintScroll.ScrollOffsetX, blueprintScroll.ScrollOffsetY, zoomPct);
        };

        RefreshPanZoomLabel(0f, 0f, statusBar.ZoomPercent);

        var horizontalBarSection = new MacStackPanel(MacOrientation.Vertical, 5f).AddRange(
            panZoomLabel,
            new ThemedSurfaceBox(standaloneHorizontalBar, cornerRadius: 8f, useSubtleTint: true)
            {
                Padding = new MacThickness(8f, 4f)
            });

        body.AddRange(workspaceToolbar, workspaceFrame, horizontalBarSection);

        return new MacCard(
            DemoStrings.T("三栏分屏布局、双向滚动与状态栏", "Collapsible 3-Pane Layout, XY Scroll & Status Bar"),
            DemoStrings.T(
                "拖动分隔线或点击按钮收起分栏，右侧画布支持上下左右平滑滚动，并可在底部调节缩放比例",
                "Drag splitters or collapse panes, pan smoothly in both directions, and adjust canvas zoom below"))
        {
            Content = body
        };
    }

    // =========================================================================
    // Helpers
    // =========================================================================

    private static float ToFloat(object? value, float fallback)
    {
        if (value is float f) return f;
        if (value is double d) return (float)d;
        if (value is int i) return i;
        if (value is decimal dec) return (float)dec;
        if (value is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            return parsed;
        return fallback;
    }

    // =========================================================================
    // Custom Visual 1: Live MacGenieMeshCalculator S-Curve Preview Widget
    // =========================================================================
    private sealed class GenieCurvePreviewWidget : MacElement
    {
        private float _progress = 0.46f;
        private MacWindowMinimizeEffect _effect = MacWindowMinimizeEffect.Genie;

        public GenieCurvePreviewWidget()
        {
            Height = 220f;
            IsHitTestVisible = false;
        }

        public float Progress
        {
            get => _progress;
            set
            {
                float clamped = MathHelper.Clamp(value, 0f, 0.95f);
                if (MathHelper.Approximately(_progress, clamped)) return;
                _progress = clamped;
                InvalidateVisual();
            }
        }

        public MacWindowMinimizeEffect Effect
        {
            get => _effect;
            set
            {
                if (_effect == value) return;
                _effect = value;
                InvalidateVisual();
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float w = float.IsInfinity(availableSize.Width) ? 340f : availableSize.Width;
            return new MacSize(w, Height ?? 220f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacCornerRadius corner = new(12f);

            canvas.Save();
            canvas.ClipRoundRect(Bounds, corner, squircle: true);

            // 1. Miniature macOS Sequoia aurora wallpaper backdrop
            var wallpaperGrad = new MacLinearGradientBrush(
                new MacPoint(0f, 0f),
                new MacPoint(1f, 1f),
                new[]
                {
                    new MacGradientStop(0f, theme.IsDark ? MacColor.FromHex("#0A1530") : MacColor.FromHex("#152B61")),
                    new MacGradientStop(0.50f, theme.IsDark ? MacColor.FromHex("#242254") : MacColor.FromHex("#3A3882")),
                    new MacGradientStop(1f, theme.IsDark ? MacColor.FromHex("#1A3548") : MacColor.FromHex("#2B5C78"))
                });
            canvas.DrawRect(Bounds, wallpaperGrad);

            // Ambient aurora blooms
            canvas.DrawEllipse(
                new MacRect(Bounds.X - Bounds.Width * 0.12f, Bounds.Y - 24f, Bounds.Width * 0.70f, Bounds.Height * 0.72f),
                new MacSolidBrush(MacColor.FromHex("#38BDF8").WithOpacity(0.20)));
            canvas.DrawEllipse(
                new MacRect(Bounds.Right - Bounds.Width * 0.56f, Bounds.Y + Bounds.Height * 0.24f, Bounds.Width * 0.68f, Bounds.Height * 0.76f),
                new MacSolidBrush(MacColor.FromHex("#C084FC").WithOpacity(0.22)));

            // 2. Miniature top macOS menu bar strip
            MacRect menuBar = new(Bounds.X, Bounds.Y, Bounds.Width, 15f);
            canvas.DrawRect(menuBar, new MacSolidBrush(MacColor.FromRgba(12, 16, 28, 0.38)));

            // Tiny status dots on right of menu bar
            for (int i = 0; i < 3; i++)
            {
                float dotX = Bounds.Right - 14f - i * 8f;
                canvas.DrawEllipse(
                    new MacRect(dotX, Bounds.Y + 5.5f, 4f, 4f),
                    new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.55)));
            }

            // 3. Miniature macOS Dock capsule at bottom
            float dockW = MathHelper.Clamp(Bounds.Width * 0.64f, 128f, 210f);
            float dockH = 22f;
            MacRect dockRect = new(
                Bounds.X + (Bounds.Width - dockW) * 0.5f,
                Bounds.Bottom - dockH - 8f,
                dockW,
                dockH);

            canvas.DrawRoundRect(
                dockRect,
                new MacCornerRadius(8f),
                new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.20)),
                stroke: MacColor.FromRgba(255, 255, 255, 0.36),
                strokeWidth: 0.85f,
                squircle: true);

            MacColor[] dockAppColors =
            {
                MacColor.FromHex("#0A84FF"),
                MacColor.FromHex("#30D158"),
                MacColor.FromHex("#FF9F0A"),
                MacColor.FromHex("#BF5AF2"),
                MacColor.FromHex("#FF375F")
            };

            const int dockIconCount = 5;
            const int targetSlotIndex = 3;
            float iconSize = 13f;
            float iconGap = 8f;
            float totalIconsW = dockIconCount * iconSize + (dockIconCount - 1) * iconGap;
            float firstIconX = dockRect.X + (dockRect.Width - totalIconsW) * 0.5f;
            float iconY = dockRect.Y + (dockRect.Height - iconSize) * 0.5f;
            MacRect targetDockRect = MacRect.Empty;

            for (int i = 0; i < dockIconCount; i++)
            {
                MacRect slot = new(firstIconX + i * (iconSize + iconGap), iconY, iconSize, iconSize);
                if (i == targetSlotIndex)
                    targetDockRect = new MacRect(slot.X - 3f, slot.Y - 1f, slot.Width + 6f, slot.Height + 2f);

                canvas.DrawRoundRect(
                    slot,
                    new MacCornerRadius(3.8f),
                    new MacSolidBrush(dockAppColors[i].WithOpacity(i == targetSlotIndex ? 0.95 : 0.72)),
                    stroke: i == targetSlotIndex ? MacColor.White.WithOpacity(0.90) : MacColor.FromRgba(255, 255, 255, 0.30),
                    strokeWidth: i == targetSlotIndex ? 1.15f : 0.6f,
                    squircle: true);
            }

            // 4. Source unwarped window rectangle (faint dashed-style reference ghost)
            float srcW = MathHelper.Clamp(Bounds.Width * 0.54f, 118f, 186f);
            float srcH = MathHelper.Clamp(Bounds.Height * 0.48f, 84f, 108f);
            MacRect sourceRect = new(
                Bounds.X + (Bounds.Width - srcW) * 0.34f,
                menuBar.Bottom + 14f,
                srcW,
                srcH);

            canvas.DrawRoundRect(
                sourceRect,
                new MacCornerRadius(8f),
                new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.04)),
                stroke: MacColor.FromRgba(255, 255, 255, 0.24),
                strokeWidth: 0.85f,
                squircle: true);

            // 5. Render real MacGenieMeshCalculator warped geometry for all animated minimize modes!
            MacWindowMinimizeEffect effectiveVisualEffect = _effect == MacWindowMinimizeEffect.None
                ? MacWindowMinimizeEffect.Genie
                : _effect;
            float opacity = MacGenieMeshCalculator.EvaluateOpacity(effectiveVisualEffect, _progress);

            if (effectiveVisualEffect == MacWindowMinimizeEffect.Scale ||
                effectiveVisualEffect == MacWindowMinimizeEffect.FadeSlide)
            {
                RenderRectPreview(canvas, sourceRect, targetDockRect, effectiveVisualEffect, opacity);
            }
            else
            {
                RenderWarpedMeshPreview(canvas, sourceRect, targetDockRect, effectiveVisualEffect, opacity);
            }

            // 6. Top-right live progress badge
            string shortEffectTag = effectiveVisualEffect switch
            {
                MacWindowMinimizeEffect.Scale => DemoStrings.T("缩放", "Scale"),
                MacWindowMinimizeEffect.FadeSlide => DemoStrings.T("轻滑", "FadeSlide"),
                MacWindowMinimizeEffect.Suck => DemoStrings.T("旋涡", "Suck"),
                MacWindowMinimizeEffect.FlipCollapse => DemoStrings.T("翻折", "Flip"),
                _ => DemoStrings.T("神奇", "Genie")
            };
            string badgeText = string.Format(
                CultureInfo.InvariantCulture,
                "{0} · {1}%",
                shortEffectTag,
                (int)Math.Round(_progress * 100f));
            MacRect badgeRect = new(Bounds.Right - 114f, menuBar.Bottom + 7f, 104f, 20f);
            canvas.DrawRoundRect(
                badgeRect,
                new MacCornerRadius(10f),
                new MacSolidBrush(MacColor.FromRgba(12, 18, 34, 0.56)),
                stroke: MacColor.FromRgba(255, 255, 255, 0.24),
                strokeWidth: 0.75f,
                squircle: false);

            MacTextStyle badgeStyle = theme.Typography.Caption2 with
            {
                FontSize = 10f,
                Weight = MacFontWeight.SemiBold,
                Color = MacColor.White,
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(badgeText, badgeRect, badgeStyle);

            canvas.Restore();

            // Outer hairline border
            MacColor rim = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.16)
                : MacColor.FromRgba(0, 0, 0, 0.12);
            canvas.DrawRoundRect(Bounds, corner, fill: null, stroke: ApplyElementOpacity(rim), strokeWidth: 1f, squircle: true);
        }

        private void RenderRectPreview(
            IMacCanvas canvas,
            MacRect src,
            MacRect dst,
            MacWindowMinimizeEffect effect,
            float opacity)
        {
            var geom = new MacGenieGeometry(Bounds, src, dst, MacDockEdge.Bottom);
            MacGenieMeshCalculator.BuildTriangleMesh(
                geom,
                effect,
                _progress,
                cols: 1,
                rows: 1,
                textureWidth: 1f,
                textureHeight: 1f,
                out MacPoint[] positions,
                out _,
                out _,
                out _);

            MacRect scaled = positions.Length >= 4
                ? new MacRect(
                    positions[0].X,
                    positions[0].Y,
                    Math.Max(1f, positions[1].X - positions[0].X),
                    Math.Max(1f, positions[2].Y - positions[0].Y))
                : MacGenieMeshCalculator.EvaluateScaleRect(src, dst, _progress);

            // Guide lines connecting source corners to scaled rect
            MacColor guideCol = MacColor.FromRgba(125, 211, 252, 0.35);
            canvas.DrawLine(new MacPoint(src.Left, src.Top), new MacPoint(scaled.Left, scaled.Top), guideCol, 0.8f);
            canvas.DrawLine(new MacPoint(src.Right, src.Top), new MacPoint(scaled.Right, scaled.Top), guideCol, 0.8f);
            canvas.DrawLine(new MacPoint(src.Left, src.Bottom), new MacPoint(scaled.Left, scaled.Bottom), guideCol, 0.8f);
            canvas.DrawLine(new MacPoint(src.Right, src.Bottom), new MacPoint(scaled.Right, scaled.Bottom), guideCol, 0.8f);

            MacCornerRadius r = new(Math.Max(3f, scaled.Width * 0.055f));
            var fill = MacLinearGradientBrush.Vertical(
                MacColor.FromRgba(96, 186, 255, 0.44 * opacity),
                MacColor.FromRgba(168, 120, 255, 0.30 * opacity));

            canvas.DrawRoundRect(
                scaled,
                r,
                fill,
                stroke: MacColor.FromRgba(224, 242, 254, 0.88 * opacity),
                strokeWidth: 1.25f,
                squircle: true);

            // Mini traffic lights scaled cleanly
            if (scaled.Width > 32f && scaled.Height > 18f)
            {
                float d = MathHelper.Clamp(scaled.Width * 0.042f, 2.2f, 4.8f);
                float ty = scaled.Top + Math.Max(3.5f, scaled.Height * 0.075f);
                MacColor[] lights =
                {
                    MacColor.FromHex("#FF5F57"),
                    MacColor.FromHex("#FEBC2E"),
                    MacColor.FromHex("#28C840")
                };
                for (int i = 0; i < 3; i++)
                {
                    float tx = scaled.Left + Math.Max(4f, scaled.Width * 0.06f) + i * (d + 2.4f);
                    canvas.DrawEllipse(new MacRect(tx, ty, d, d), new MacSolidBrush(lights[i].WithOpacity(opacity)));
                }
            }
        }

        private void RenderWarpedMeshPreview(
            IMacCanvas canvas,
            MacRect src,
            MacRect dst,
            MacWindowMinimizeEffect effect,
            float opacity)
        {
            const int cols = 8;
            const int rows = 14;
            int stride = cols + 1;

            var geom = new MacGenieGeometry(Bounds, src, dst, MacDockEdge.Bottom);
            MacGenieMeshCalculator.BuildTriangleMesh(
                geom,
                effect,
                _progress,
                cols,
                rows,
                textureWidth: 1f,
                textureHeight: 1f,
                out MacPoint[] positions,
                out _,
                out _,
                out _);

            if (positions.Length < stride * (rows + 1))
                return;

            MacPoint VertexAt(int r, int c) => positions[r * stride + c];

            // 1. Build closed outer silhouette polygon
            var silhouette = new MacVectorPath();
            MacPoint p0 = VertexAt(0, 0);
            silhouette.MoveTo(p0.X, p0.Y);

            for (int c = 1; c <= cols; c++)
            {
                MacPoint pt = VertexAt(0, c);
                silhouette.LineTo(pt.X, pt.Y);
            }
            for (int r = 1; r <= rows; r++)
            {
                MacPoint pt = VertexAt(r, cols);
                silhouette.LineTo(pt.X, pt.Y);
            }
            for (int c = cols - 1; c >= 0; c--)
            {
                MacPoint pt = VertexAt(rows, c);
                silhouette.LineTo(pt.X, pt.Y);
            }
            for (int r = rows - 1; r >= 1; r--)
            {
                MacPoint pt = VertexAt(r, 0);
                silhouette.LineTo(pt.X, pt.Y);
            }
            silhouette.Close();

            var glassFill = MacLinearGradientBrush.Vertical(
                MacColor.FromRgba(96, 186, 255, 0.44 * opacity),
                MacColor.FromRgba(168, 120, 255, 0.28 * opacity));
            canvas.DrawPath(silhouette, glassFill, stroke: null, strokeWidth: 0f);

            // 2. Warped miniature titlebar band (top ~21% of rows)
            const int titleRow = 3;
            var titleBand = new MacVectorPath();
            titleBand.MoveTo(p0.X, p0.Y);
            for (int c = 1; c <= cols; c++)
            {
                MacPoint pt = VertexAt(0, c);
                titleBand.LineTo(pt.X, pt.Y);
            }
            for (int r = 1; r <= titleRow; r++)
            {
                MacPoint pt = VertexAt(r, cols);
                titleBand.LineTo(pt.X, pt.Y);
            }
            for (int c = cols - 1; c >= 0; c--)
            {
                MacPoint pt = VertexAt(titleRow, c);
                titleBand.LineTo(pt.X, pt.Y);
            }
            for (int r = titleRow - 1; r >= 1; r--)
            {
                MacPoint pt = VertexAt(r, 0);
                titleBand.LineTo(pt.X, pt.Y);
            }
            titleBand.Close();
            canvas.DrawPath(titleBand, new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.20 * opacity)));

            // 3. Interior warped mesh grid lines (vertical iso-columns & horizontal iso-rows)
            MacColor meshStroke = MacColor.FromRgba(186, 230, 253, 0.48 * opacity);
            for (int c = 1; c < cols; c++)
            {
                var colPath = new MacVectorPath();
                for (int r = 0; r <= rows; r++)
                {
                    MacPoint pt = VertexAt(r, c);
                    if (r == 0) colPath.MoveTo(pt.X, pt.Y);
                    else colPath.LineTo(pt.X, pt.Y);
                }
                canvas.DrawPath(colPath, fill: null, stroke: meshStroke, strokeWidth: 0.75f);
            }

            for (int r = 1; r < rows; r += 2)
            {
                var rowPath = new MacVectorPath();
                for (int c = 0; c <= cols; c++)
                {
                    MacPoint pt = VertexAt(r, c);
                    if (c == 0) rowPath.MoveTo(pt.X, pt.Y);
                    else rowPath.LineTo(pt.X, pt.Y);
                }
                canvas.DrawPath(rowPath, fill: null, stroke: meshStroke, strokeWidth: 0.70f);
            }

            // 4. Outer crisp specular glass silhouette stroke
            canvas.DrawPath(
                silhouette,
                fill: null,
                stroke: MacColor.FromRgba(224, 242, 254, 0.90 * opacity),
                strokeWidth: 1.3f,
                roundCap: true);

            // 5. Warped miniature red / amber / green traffic lights along row 1
            MacPoint rowL = VertexAt(1, 0);
            MacPoint rowR = VertexAt(1, cols);
            float dxSpan = rowR.X - rowL.X;
            float dySpan = rowR.Y - rowL.Y;
            float rowSpan = (float)Math.Sqrt(dxSpan * dxSpan + dySpan * dySpan);
            if (rowSpan > 26f)
            {
                float dotD = MathHelper.Clamp(rowSpan * 0.036f, 2.5f, 5.0f);
                MacColor[] lights =
                {
                    MacColor.FromHex("#FF5F57"),
                    MacColor.FromHex("#FEBC2E"),
                    MacColor.FromHex("#28C840")
                };
                float[] uPositions = { 0.08f, 0.145f, 0.21f };
                for (int i = 0; i < 3; i++)
                {
                    float colF = uPositions[i] * cols;
                    int c0 = MathHelper.Clamp((int)Math.Floor(colF), 0, cols - 1);
                    float frac = colF - c0;
                    MacPoint a = VertexAt(1, c0);
                    MacPoint b = VertexAt(1, c0 + 1);
                    float px = MathHelper.Lerp(a.X, b.X, frac);
                    float py = MathHelper.Lerp(a.Y, b.Y, frac);
                    canvas.DrawEllipse(
                        new MacRect(px - dotD * 0.5f, py - dotD * 0.5f, dotD, dotD),
                        new MacSolidBrush(lights[i].WithOpacity(opacity)));
                }
            }
        }
    }

    // =========================================================================
    // Custom Visual 2: Fixed-Height Centered Stage for Hero MacSvgIcon
    // =========================================================================
    private sealed class SvgHeroStage : MacElement
    {
        private readonly MacSvgIcon _icon;
        private MacColor _accentGlow = MacColor.FromHex("#007AFF");

        public SvgHeroStage(MacSvgIcon icon)
        {
            _icon = icon;
            Height = 104f;
            AddChild(icon);
        }

        public MacColor AccentGlow
        {
            get => _accentGlow;
            set
            {
                if (_accentGlow == value) return;
                _accentGlow = value;
                InvalidateVisual();
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            _icon.Measure(new MacSize(float.PositiveInfinity, float.PositiveInfinity));
            float w = float.IsInfinity(availableSize.Width) ? 240f : availableSize.Width;
            return new MacSize(w, Height ?? 104f);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            MacSize desired = _icon.Measure(new MacSize(bounds.Width, bounds.Height));
            float x = bounds.X + (bounds.Width - desired.Width) * 0.5f;
            float y = bounds.Y + (bounds.Height - desired.Height) * 0.5f;
            _icon.Arrange(new MacRect(x, y, desired.Width, desired.Height));
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty) return;

            MacTheme theme = EffectiveTheme;
            MacCornerRadius corner = new(10f);

            canvas.Save();
            canvas.ClipRoundRect(Bounds, corner, squircle: true);

            MacColor bg = theme.IsDark
                ? MacColor.FromRgba(18, 22, 32, 0.72)
                : MacColor.FromRgba(255, 255, 255, 0.85);
            canvas.DrawRect(Bounds, new MacSolidBrush(ApplyElementOpacity(bg)));

            // Subtle Retina guide crosshairs
            MacColor guide = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.065)
                : MacColor.FromRgba(0, 0, 0, 0.055);
            canvas.DrawLine(new MacPoint(Bounds.Left + 12f, Bounds.CenterY), new MacPoint(Bounds.Right - 12f, Bounds.CenterY), guide, 0.8f);
            canvas.DrawLine(new MacPoint(Bounds.CenterX, Bounds.Top + 10f), new MacPoint(Bounds.CenterX, Bounds.Bottom - 10f), guide, 0.8f);

            // Soft tint bloom centered behind the SVG vector icon
            float glowR = 44f;
            canvas.DrawEllipse(
                new MacRect(Bounds.CenterX - glowR, Bounds.CenterY - glowR, glowR * 2f, glowR * 2f),
                new MacSolidBrush(_accentGlow.WithOpacity(theme.IsDark ? 0.18 : 0.11)));

            canvas.Restore();

            MacColor border = theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.10)
                : MacColor.FromRgba(0, 0, 0, 0.08);
            canvas.DrawRoundRect(Bounds, corner, fill: null, stroke: ApplyElementOpacity(border), strokeWidth: 0.9f, squircle: true);
        }
    }

    // =========================================================================
    // Custom Visual 3: Clickable Preset Tile for MacSvgPresets Gallery
    // =========================================================================
    private sealed class SvgPresetTile : MacElement
    {
        private readonly MacSvgIcon _icon;
        private bool _isSelected;
        private bool _pressed;

        public event Action? Clicked;

        public SvgPresetTile(string presetName)
        {
            PresetName = presetName;
            Width = 72f;
            Height = 54f;
            Cursor = MacCursorType.Hand;

            _icon = new MacSvgIcon(presetName, 20f)
            {
                UseStrokeMode = true,
                StrokeWidth = 1.65f
            };
            AddChild(_icon);
        }

        public string PresetName { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                InvalidateVisual();
            }
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || !IsEnabled) return;
            _pressed = true;
            e.Handled = true;
            InvalidateVisual();
        }

        public override void OnPointerReleased(MacPointerEventArgs e)
        {
            if (!_pressed) return;
            _pressed = false;
            e.Handled = true;
            InvalidateVisual();
            if (Bounds.Contains(e.Position) && IsEnabled)
                Clicked?.Invoke();
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            _icon.Measure(new MacSize(20f, 20f));
            return new MacSize(72f, 54f);
        }

        protected override void ArrangeOverride(MacRect bounds)
        {
            _icon.Arrange(new MacRect(bounds.X + (bounds.Width - 20f) * 0.5f, bounds.Y + 8f, 20f, 20f));
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty) return;

            MacTheme theme = EffectiveTheme;
            MacCornerRadius corner = new(9f);

            MacColor bg = _isSelected
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                : _pressed
                    ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.12) : MacColor.FromRgba(0, 0, 0, 0.08))
                    : IsHovered
                        ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.045))
                        : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.04) : MacColor.FromRgba(0, 0, 0, 0.025));

            MacColor border = _isSelected
                ? theme.AccentColor.WithOpacity(0.75)
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.11) : theme.BorderLow);

            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(bg)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: _isSelected ? 1.25f : 0.85f,
                squircle: true);

            _icon.StrokeColor = _isSelected
                ? (theme.IsDark ? theme.AccentLight : theme.AccentColor)
                : theme.LabelColor;

            MacTextStyle captionStyle = theme.Typography.Caption2 with
            {
                FontSize = 9.5f,
                Weight = _isSelected ? MacFontWeight.SemiBold : MacFontWeight.Regular,
                Color = ApplyElementOpacity(_isSelected ? (theme.IsDark ? theme.AccentLight : theme.AccentDark) : theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(
                PresetName,
                new MacRect(Bounds.X + 3f, Bounds.Bottom - 20f, Bounds.Width - 6f, 15f),
                captionStyle);
        }
    }

    // =========================================================================
    // Custom Visual 4: 680x340 Bidirectional Blueprint Grid Canvas
    // =========================================================================
    private sealed class BlueprintCanvasBox : MacElement
    {
        private string _activeTitle = "MacUI.Sharp Mesh Blueprint";
        private int _zoomPercent = 100;

        public BlueprintCanvasBox()
        {
            Width = 680f;
            Height = 340f;
            IsHitTestVisible = false;
        }

        public string ActiveTitle
        {
            get => _activeTitle;
            set
            {
                string next = value ?? string.Empty;
                if (string.Equals(_activeTitle, next, StringComparison.Ordinal)) return;
                _activeTitle = next;
                InvalidateVisual();
            }
        }

        public int ZoomPercent
        {
            get => _zoomPercent;
            set
            {
                if (_zoomPercent == value) return;
                _zoomPercent = value;
                InvalidateVisual();
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize) => new(680f, 340f);

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty) return;

            MacTheme theme = EffectiveTheme;
            MacColor bg = theme.IsDark
                ? MacColor.FromHex("#141925")
                : MacColor.FromHex("#F4F8FF");
            canvas.DrawRect(Bounds, new MacSolidBrush(ApplyElementOpacity(bg)));

            // Minor 20px and Major 80px architectural blueprint gridlines
            MacColor minorLine = theme.IsDark
                ? MacColor.FromRgba(90, 175, 255, 0.065)
                : MacColor.FromRgba(0, 122, 255, 0.06);
            MacColor majorLine = theme.IsDark
                ? MacColor.FromRgba(90, 175, 255, 0.16)
                : MacColor.FromRgba(0, 122, 255, 0.14);

            for (float x = 0f; x <= Bounds.Width; x += 20f)
            {
                bool isMajor = ((int)Math.Round(x) % 80) == 0;
                canvas.DrawLine(
                    new MacPoint(Bounds.X + x, Bounds.Y),
                    new MacPoint(Bounds.X + x, Bounds.Bottom),
                    isMajor ? majorLine : minorLine,
                    isMajor ? 0.9f : 0.6f,
                    roundCap: false);
            }

            for (float y = 0f; y <= Bounds.Height; y += 20f)
            {
                bool isMajor = ((int)Math.Round(y) % 80) == 0;
                canvas.DrawLine(
                    new MacPoint(Bounds.X, Bounds.Y + y),
                    new MacPoint(Bounds.Right, Bounds.Y + y),
                    isMajor ? majorLine : minorLine,
                    isMajor ? 0.9f : 0.6f,
                    roundCap: false);
            }

            // Coordinate zone badges (A1 .. D2) across the wide 680x340 surface
            MacTextStyle coordStyle = theme.Typography.Caption2 with
            {
                FontSize = 10f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(theme.AccentColor.WithOpacity(theme.IsDark ? 0.72 : 0.62)),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center
            };

            string[] colNames = { "A", "B", "C", "D" };
            for (int row = 0; row < 2; row++)
            {
                for (int col = 0; col < 4; col++)
                {
                    float zx = Bounds.X + 18f + col * 160f;
                    float zy = Bounds.Y + 14f + row * 160f;
                    canvas.DrawText(
                        colNames[col] + (row + 1).ToString(CultureInfo.InvariantCulture) + " · " + (col * 160).ToString(CultureInfo.InvariantCulture) + "px",
                        new MacRect(zx, zy, 120f, 16f),
                        coordStyle);
                }
            }

            // Center schematic card demonstrating active item & zoom state
            MacRect schematic = new(Bounds.X + 44f, Bounds.Y + 52f, 270f, 114f);
            canvas.DrawRoundRect(
                schematic,
                new MacCornerRadius(12f),
                new MacSolidBrush(theme.IsDark ? MacColor.FromRgba(30, 42, 64, 0.84) : MacColor.FromRgba(255, 255, 255, 0.90)),
                stroke: theme.AccentColor.WithOpacity(0.55),
                strokeWidth: 1.15f,
                squircle: true);

            MacTextStyle titleStyle = theme.Typography.Callout with
            {
                FontSize = 13f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(theme.LabelColor),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            MacTextStyle subStyle = theme.Typography.Caption1 with
            {
                FontSize = 11f,
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(_activeTitle, new MacRect(schematic.X + 14f, schematic.Y + 14f, schematic.Width - 28f, 20f), titleStyle);
            canvas.DrawText(
                DemoStrings.F("680 × 340 px · 缩放 {0}%", "680 × 340 px · Zoom {0}%", _zoomPercent),
                new MacRect(schematic.X + 14f, schematic.Y + 38f, schematic.Width - 28f, 18f),
                subStyle);

            // Mini vector waveform inside schematic card
            var wave = new MacVectorPath();
            for (int i = 0; i <= 24; i++)
            {
                float t = i / 24f;
                float wx = schematic.X + 14f + t * (schematic.Width - 28f);
                float wy = schematic.Bottom - 26f - (float)(Math.Sin(t * Math.PI * 2.0) * 12.0);
                if (i == 0) wave.MoveTo(wx, wy);
                else wave.LineTo(wx, wy);
            }
            canvas.DrawPath(wave, fill: null, stroke: theme.AccentColor, strokeWidth: 1.75f, roundCap: true);

            // Far-right target node (encourages scrolling right & down!)
            MacRect rightNode = new(Bounds.X + 412f, Bounds.Y + 188f, 224f, 108f);
            canvas.DrawRoundRect(
                rightNode,
                new MacCornerRadius(12f),
                new MacSolidBrush(theme.IsDark ? MacColor.FromRgba(44, 30, 68, 0.80) : MacColor.FromRgba(248, 242, 255, 0.92)),
                stroke: MacColor.FromHex("#AF52DE").WithOpacity(0.58),
                strokeWidth: 1.15f,
                squircle: true);

            canvas.DrawText(
                DemoStrings.T("右下角内容卡片 · D2", "Bottom-Right Card · D2"),
                new MacRect(rightNode.X + 14f, rightNode.Y + 18f, rightNode.Width - 28f, 20f),
                titleStyle);
            canvas.DrawText(
                DemoStrings.T("按住 Shift + 滚轮，或拖动底部滚动条", "Shift + Wheel or drag the bottom bar"),
                new MacRect(rightNode.X + 14f, rightNode.Y + 46f, rightNode.Width - 28f, 18f),
                subStyle);

            // Connecting Bezier wire between schematic and rightNode
            var connector = new MacVectorPath()
                .MoveTo(schematic.Right, schematic.CenterY)
                .CubicTo(schematic.Right + 60f, schematic.CenterY, rightNode.Left - 60f, rightNode.CenterY, rightNode.Left, rightNode.CenterY);
            canvas.DrawPath(connector, fill: null, stroke: MacColor.FromHex("#AF52DE").WithOpacity(0.68), strokeWidth: 1.4f, roundCap: true);
        }
    }

    // =========================================================================
    // Custom Visual 5: Theme-Reactive Squircle Surface Container
    // =========================================================================
    private sealed class ThemedSurfaceBox : MacElement
    {
        private readonly float _cornerRadius;
        private readonly bool _useSubtleTint;
        private readonly bool _drawBorder;

        public ThemedSurfaceBox(MacElement content, float cornerRadius = 10f, bool useSubtleTint = false, bool drawBorder = true)
        {
            _cornerRadius = cornerRadius;
            _useSubtleTint = useSubtleTint;
            _drawBorder = drawBorder;
            AddChild(content);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacColor fill = _useSubtleTint
                ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.045) : MacColor.FromRgba(0, 0, 0, 0.028))
                : (theme.IsDark ? MacColor.FromRgba(30, 32, 39, 0.85) : MacColor.FromRgba(255, 255, 255, 0.88));

            if (_cornerRadius > 0.1f)
            {
                canvas.DrawRoundRect(
                    Bounds,
                    new MacCornerRadius(_cornerRadius),
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    stroke: null,
                    strokeWidth: 0f,
                    squircle: true);
            }
            else
            {
                canvas.DrawRect(
                    Bounds,
                    new MacSolidBrush(ApplyElementOpacity(fill)),
                    stroke: null,
                    strokeWidth: 0f);
            }
        }

        protected override void RenderChildren(IMacCanvas canvas)
        {
            if (ClipToBounds && _cornerRadius > 0.1f && !Bounds.IsEmpty)
            {
                canvas.Save();
                try
                {
                    canvas.ClipRoundRect(Bounds, new MacCornerRadius(_cornerRadius), squircle: true);
                    base.RenderChildren(canvas);
                }
                finally
                {
                    canvas.Restore();
                }
            }
            else
            {
                base.RenderChildren(canvas);
            }

            if (_drawBorder && !Bounds.IsEmpty)
            {
                MacTheme theme = EffectiveTheme;
                MacColor border = theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.12) : theme.BorderLow;
                if (_cornerRadius > 0.1f)
                {
                    canvas.DrawRoundRect(
                        Bounds,
                        new MacCornerRadius(_cornerRadius),
                        fill: null,
                        stroke: ApplyElementOpacity(border),
                        strokeWidth: 1f,
                        squircle: true);
                }
                else
                {
                    canvas.DrawRect(
                        Bounds,
                        fill: null,
                        stroke: ApplyElementOpacity(border),
                        strokeWidth: 1f);
                }
            }
        }
    }

    // =========================================================================
    // Custom Visual 6: Virtualized-Render 342-Icon Vector Gallery Grid
    // =========================================================================
    private sealed class IconCatalogGridElement : MacElement
    {
        private const float TargetCellWidth = 86f;
        private const float CellHeight = 56f;
        private const float CellGap = 6f;

        private IReadOnlyList<MacIconMetadata> _items;
        private int _hoveredIndex = -1;
        private int _pressedIndex = -1;
        private MacIconGlyph _selectedGlyph = MacIconGlyph.None;

        public event Action<MacIconMetadata>? IconClicked;

        public IconCatalogGridElement(IReadOnlyList<MacIconMetadata> initialItems)
        {
            _items = initialItems ?? Array.Empty<MacIconMetadata>();
            Padding = new MacThickness(4f);
            Cursor = MacCursorType.Arrow;
        }

        public void SetItems(IReadOnlyList<MacIconMetadata> items)
        {
            _items = items ?? Array.Empty<MacIconMetadata>();
            _hoveredIndex = -1;
            _pressedIndex = -1;
            InvalidateMeasure();
            InvalidateVisual();
        }

        private static int ComputeColumns(float innerWidth)
        {
            if (innerWidth <= TargetCellWidth)
                return 1;
            return Math.Max(1, (int)Math.Floor((innerWidth + CellGap) / (TargetCellWidth + CellGap)));
        }

        private int HitTestIndex(MacPoint point)
        {
            if (_items.Count == 0 || Bounds.IsEmpty)
                return -1;

            MacRect inner = Bounds.Deflate(Padding);
            if (inner.Width <= 1f || !inner.Contains(point))
                return -1;

            int cols = ComputeColumns(inner.Width);
            float cellW = (inner.Width - (cols - 1) * CellGap) / cols;
            float strideX = cellW + CellGap;
            float strideY = CellHeight + CellGap;

            float relX = point.X - inner.X;
            float relY = point.Y - inner.Y;
            if (relX < 0f || relY < 0f)
                return -1;

            int col = (int)Math.Floor(relX / strideX);
            int row = (int)Math.Floor(relY / strideY);
            if (col < 0 || col >= cols || row < 0)
                return -1;

            if (relX - col * strideX > cellW || relY - row * strideY > CellHeight)
                return -1;

            int idx = row * cols + col;
            return idx >= 0 && idx < _items.Count ? idx : -1;
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            int idx = HitTestIndex(e.Position);
            Cursor = idx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
            if (_hoveredIndex != idx)
            {
                _hoveredIndex = idx;
                InvalidateVisual();
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            Cursor = MacCursorType.Arrow;
            if (_hoveredIndex != -1 || _pressedIndex != -1)
            {
                _hoveredIndex = -1;
                _pressedIndex = -1;
                InvalidateVisual();
            }
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || !IsEnabled)
                return;

            int idx = HitTestIndex(e.Position);
            if (idx >= 0)
            {
                _pressedIndex = idx;
                e.Handled = true;
                InvalidateVisual();
            }
        }

        public override void OnPointerReleased(MacPointerEventArgs e)
        {
            if (_pressedIndex < 0)
                return;

            int pressed = _pressedIndex;
            _pressedIndex = -1;
            e.Handled = true;

            int released = HitTestIndex(e.Position);
            if (released == pressed && released >= 0 && released < _items.Count && IsEnabled)
            {
                MacIconMetadata meta = _items[released];
                _selectedGlyph = meta.Glyph;
                InvalidateVisual();
                IconClicked?.Invoke(meta);
            }
            else
            {
                InvalidateVisual();
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float outerW = float.IsInfinity(availableSize.Width) ? 780f : Math.Max(120f, availableSize.Width);
            float innerW = Math.Max(60f, outerW - Padding.Horizontal);

            if (_items.Count == 0)
                return new MacSize(outerW, 116f);

            int cols = ComputeColumns(innerW);
            int rows = (_items.Count + cols - 1) / cols;
            float totalH = rows * CellHeight + Math.Max(0, rows - 1) * CellGap + Padding.Vertical;
            return new MacSize(outerW, totalH);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacRect inner = Bounds.Deflate(Padding);

            if (_items.Count == 0)
            {
                MacTextStyle emptyStyle = theme.Typography.Subheadline with
                {
                    Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(
                    DemoStrings.T("未找到匹配的内置矢量图标，请尝试其他关键词或切换分类。", "No matching icons found — try another keyword or category."),
                    inner,
                    emptyStyle);
                return;
            }

            int cols = ComputeColumns(inner.Width);
            int totalRows = (_items.Count + cols - 1) / cols;
            float cellW = (inner.Width - (cols - 1) * CellGap) / cols;
            float strideX = cellW + CellGap;
            float strideY = CellHeight + CellGap;

            int firstRow = 0;
            int lastRow = totalRows - 1;
            if (Parent is MacScrollViewer sv && !sv.Bounds.IsEmpty)
            {
                float visTop = sv.Bounds.Top - 10f;
                float visBottom = sv.Bounds.Bottom + 10f;
                firstRow = MathHelper.Clamp((int)Math.Floor((visTop - inner.Y) / strideY), 0, totalRows - 1);
                lastRow = MathHelper.Clamp((int)Math.Ceiling((visBottom - inner.Y) / strideY), 0, totalRows - 1);
            }

            var cellCorner = new MacCornerRadius(8f);
            MacTextStyle nameStyleBase = theme.Typography.Caption2 with
            {
                FontSize = 9.5f,
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            for (int r = firstRow; r <= lastRow; r++)
            {
                float y = inner.Y + r * strideY;
                int rowStartIdx = r * cols;
                for (int c = 0; c < cols; c++)
                {
                    int idx = rowStartIdx + c;
                    if (idx >= _items.Count)
                        break;

                    MacIconMetadata meta = _items[idx];
                    bool isSelected = meta.Glyph == _selectedGlyph;
                    bool isHovered = idx == _hoveredIndex;
                    bool isPressed = idx == _pressedIndex;

                    var cellRect = new MacRect(inner.X + c * strideX, y, cellW, CellHeight);

                    MacColor bg = isSelected
                        ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.25 : 0.14)
                        : isPressed
                            ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.14) : MacColor.FromRgba(0, 0, 0, 0.09))
                            : isHovered
                                ? (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.09) : MacColor.FromRgba(0, 0, 0, 0.05))
                                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.035) : MacColor.FromRgba(255, 255, 255, 0.68));

                    MacColor border = isSelected
                        ? theme.AccentColor.WithOpacity(0.75)
                        : isHovered
                            ? theme.AccentColor.WithOpacity(0.38)
                            : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.065));

                    canvas.DrawRoundRect(
                        cellRect,
                        cellCorner,
                        new MacSolidBrush(ApplyElementOpacity(bg)),
                        stroke: ApplyElementOpacity(border),
                        strokeWidth: isSelected ? 1.2f : 0.8f,
                        squircle: true);

                    const float glyphSize = 20f;
                    var glyphRect = new MacRect(
                        cellRect.X + (cellRect.Width - glyphSize) * 0.5f,
                        cellRect.Y + 9f,
                        glyphSize,
                        glyphSize);

                    MacColor glyphColor = isSelected || isHovered
                        ? (theme.IsDark ? theme.AccentLight : theme.AccentColor)
                        : theme.LabelColor;

                    MacGlyphPaths.DrawGlyph(canvas, meta.Glyph, glyphRect, ApplyElementOpacity(glyphColor), strokeWidth: 1.6f);

                    MacTextStyle captionStyle = nameStyleBase with
                    {
                        Weight = isSelected ? MacFontWeight.SemiBold : MacFontWeight.Regular,
                        Color = ApplyElementOpacity(isSelected
                            ? (theme.IsDark ? theme.AccentLight : theme.AccentDark)
                            : theme.SecondaryLabelColor)
                    };

                    canvas.DrawText(
                        meta.Name,
                        new MacRect(cellRect.X + 4f, cellRect.Bottom - 20f, Math.Max(0f, cellRect.Width - 8f), 15f),
                        captionStyle);
                }
            }
        }
    }

    // =========================================================================
    // Custom Visual 7: Draggable Payload Chip using MacDragDrop.BeginPendingDrag
    // =========================================================================
    private sealed class DraggablePayloadChip : MacElement
    {
        private readonly string _label;
        private readonly MacIconGlyph _icon;
        private readonly Func<MacDataObject> _dataFactory;
        private readonly MacDragDropEffects _allowedEffects;
        private readonly string _previewLabel;
        private bool _pressed;

        public DraggablePayloadChip(
            string label,
            MacIconGlyph icon,
            Func<MacDataObject> dataFactory,
            MacDragDropEffects allowedEffects,
            string previewLabel)
        {
            _label = label ?? string.Empty;
            _icon = icon;
            _dataFactory = dataFactory;
            _allowedEffects = allowedEffects;
            _previewLabel = previewLabel ?? string.Empty;
            Cursor = MacCursorType.Hand;
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || !IsEnabled)
                return;

            _pressed = true;
            e.Handled = true;
            InvalidateVisual();

            MacDragDrop.BeginPendingDrag(
                source: this,
                startPosition: e.Position,
                dataFactory: _dataFactory,
                allowedEffects: _allowedEffects,
                previewLabel: _previewLabel,
                thresholdDip: 5f);
        }

        public override void OnPointerReleased(MacPointerEventArgs e)
        {
            if (_pressed)
            {
                _pressed = false;
                InvalidateVisual();
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            if (_pressed)
            {
                _pressed = false;
                InvalidateVisual();
            }
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            MacTheme theme = EffectiveTheme;
            MacTextStyle style = theme.Typography.Caption1 with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold
            };
            float textW = MacTextMetrics.MeasureSingleLineWidth(_label, style);
            return new MacSize(Math.Max(92f, 10f + 11f + 4f + 13f + 6f + textW + 12f), 28f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            var corner = new MacCornerRadius(Bounds.Height * 0.5f);

            MacColor bg = _pressed
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.28 : 0.18)
                : IsHovered
                    ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.18 : 0.11)
                    : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(255, 255, 255, 0.88));

            MacColor border = IsHovered || _pressed
                ? theme.AccentColor.WithOpacity(0.65)
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : theme.BorderMid);

            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(bg)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: 1f,
                squircle: false);

            var gripRect = new MacRect(Bounds.X + 8f, Bounds.Y + (Bounds.Height - 11f) * 0.5f, 11f, 11f);
            MacGlyphPaths.DrawGlyph(canvas, MacIconGlyph.GripVertical, gripRect, ApplyElementOpacity(theme.TertiaryLabelColor), 1.4f);

            var iconRect = new MacRect(gripRect.Right + 3f, Bounds.Y + (Bounds.Height - 13f) * 0.5f, 13f, 13f);
            MacGlyphPaths.DrawGlyph(canvas, _icon, iconRect, ApplyElementOpacity(theme.AccentColor), 1.55f);

            MacTextStyle textStyle = theme.Typography.Caption1 with
            {
                FontSize = 11.5f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(theme.LabelColor),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(
                _label,
                new MacRect(iconRect.Right + 6f, Bounds.Y, Math.Max(0f, Bounds.Right - iconRect.Right - 14f), Bounds.Height),
                textStyle);
        }
    }

    // =========================================================================
    // Custom Visual 8: AllowDrop Target Zone with Live DragEnter/DragOver Glow
    // =========================================================================
    private sealed class InteractiveDropZone : MacElement
    {
        private bool _isDragOver;
        private MacDragDropEffects _hoverEffect = MacDragDropEffects.None;
        private int _dropCount;
        private string? _lastSummary;
        private MacDragDropEffects _lastEffect = MacDragDropEffects.None;

        public event Action<string, MacDragDropEffects>? PayloadDropped;

        public InteractiveDropZone()
        {
            AllowDrop = true;
            Height = 96f;
            Padding = new MacThickness(14f, 10f);
        }

        private static MacDragDropEffects ResolveEffect(MacDragEventArgs e)
        {
            MacDragDropEffects allowed = e.AllowedEffects;
            if ((e.Modifiers & MacKeyModifiers.Control) != 0 && (allowed & MacDragDropEffects.Copy) != 0)
                return MacDragDropEffects.Copy;
            if ((e.Modifiers & MacKeyModifiers.Alt) != 0 && (allowed & MacDragDropEffects.Link) != 0)
                return MacDragDropEffects.Link;
            if ((e.Modifiers & MacKeyModifiers.Shift) != 0 && (allowed & MacDragDropEffects.Move) != 0)
                return MacDragDropEffects.Move;
            if ((allowed & MacDragDropEffects.Copy) != 0)
                return MacDragDropEffects.Copy;
            if ((allowed & MacDragDropEffects.Move) != 0)
                return MacDragDropEffects.Move;
            if ((allowed & MacDragDropEffects.Link) != 0)
                return MacDragDropEffects.Link;
            return MacDragDropEffects.None;
        }

        public override void OnDragEnter(MacDragEventArgs e)
        {
            MacDragDropEffects effect = ResolveEffect(e);
            e.Effects = effect;
            e.Handled = effect != MacDragDropEffects.None;
            _isDragOver = true;
            _hoverEffect = effect;
            InvalidateVisual();
        }

        public override void OnDragOver(MacDragEventArgs e)
        {
            MacDragDropEffects effect = ResolveEffect(e);
            e.Effects = effect;
            e.Handled = effect != MacDragDropEffects.None;
            _isDragOver = true;
            _hoverEffect = effect;
            InvalidateVisual();
        }

        public override void OnDragLeave()
        {
            _isDragOver = false;
            _hoverEffect = MacDragDropEffects.None;
            InvalidateVisual();
        }

        public override void OnDrop(MacDragEventArgs e)
        {
            MacDragDropEffects effect = e.Effects != MacDragDropEffects.None
                ? e.Effects
                : ResolveEffect(e);

            e.Effects = effect;
            e.Handled = true;
            _isDragOver = false;
            _hoverEffect = MacDragDropEffects.None;
            _dropCount++;
            _lastEffect = effect;

            string summary = SummarizePayload(e.Data, e.IsExternalOsDrag);
            _lastSummary = summary;
            InvalidateVisual();
            PayloadDropped?.Invoke(summary, effect);
        }

        private static string SummarizePayload(MacDataObject data, bool isExternalOsDrag)
        {
            var parts = new List<string>(4);
            if (isExternalOsDrag)
                parts.Add(DemoStrings.T("系统拖拽", "OS Drag"));

            if (data.Files != null && data.Files.Count > 0)
            {
                string firstFile = Path.GetFileName(data.Files[0]);
                if (string.IsNullOrEmpty(firstFile))
                    firstFile = data.Files[0];
                parts.Add(DemoStrings.F("{0} 个文件 ({1})", "{0} file(s) ({1})", data.Files.Count, firstFile));
            }

            if (data.Image != null)
            {
                string imgLabel = data.Image.PixelWidth > 0 && data.Image.PixelHeight > 0
                    ? string.Format(CultureInfo.InvariantCulture, "Image {0}x{1}", data.Image.PixelWidth, data.Image.PixelHeight)
                    : "Image";
                parts.Add(imgLabel);
            }

            if (!string.IsNullOrEmpty(data.Html))
                parts.Add("HTML");

            if (!string.IsNullOrEmpty(data.Text))
            {
                string snippet = data.Text!.Trim();
                if (snippet.Length > 34)
                    snippet = snippet.Substring(0, 33) + "…";
                parts.Add("\"" + snippet + "\"");
            }

            return parts.Count > 0
                ? string.Join(" · ", parts)
                : DemoStrings.T("空数据载荷", "Empty payload");
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float w = float.IsInfinity(availableSize.Width) ? 340f : availableSize.Width;
            return new MacSize(w, Height ?? 96f);
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            var corner = new MacCornerRadius(10f);

            MacColor fill = _isDragOver
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.22 : 0.12)
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.035) : MacColor.FromRgba(255, 255, 255, 0.72));

            MacColor border = _isDragOver
                ? theme.AccentColor
                : (_dropCount > 0
                    ? MacSystemColors.SystemGreen.Resolve(theme.IsDark).WithOpacity(0.55)
                    : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.16) : theme.BorderMid));

            canvas.DrawRoundRect(
                Bounds,
                corner,
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: ApplyElementOpacity(border),
                strokeWidth: _isDragOver ? 1.8f : 1.0f,
                squircle: true);

            MacRect inner = Bounds.Deflate(Padding);
            const float iconSize = 20f;
            var iconRect = new MacRect(
                inner.X + (inner.Width - iconSize) * 0.5f,
                inner.Y + 4f,
                iconSize,
                iconSize);

            MacIconGlyph icon = _isDragOver
                ? MacIconGlyph.Download
                : (_dropCount > 0 ? MacIconGlyph.CheckCircle : MacIconGlyph.Inbox);
            MacColor iconColor = _isDragOver
                ? theme.AccentColor
                : (_dropCount > 0 ? MacSystemColors.SystemGreen.Resolve(theme.IsDark) : theme.SecondaryLabelColor);

            MacGlyphPaths.DrawGlyph(canvas, icon, iconRect, ApplyElementOpacity(iconColor), 1.65f);

            string headline = _isDragOver
                ? DemoStrings.F("松开即可放置（效果：{0}）", "Release to drop ({0})", _hoverEffect.ToString())
                : _dropCount > 0
                    ? DemoStrings.F("已放置 #{0} · 效果：{1}", "Dropped #{0} · Effect: {1}", _dropCount, _lastEffect.ToString())
                    : DemoStrings.T("将上方筹码拖放到此处（AllowDrop = true）", "Drop any chip here (AllowDrop = true)");

            string subline = _isDragOver
                ? DemoStrings.T("OnDragEnter / OnDragOver 实时高亮生效中", "Live OnDragEnter / OnDragOver highlight active")
                : !string.IsNullOrEmpty(_lastSummary)
                    ? _lastSummary!
                    : DemoStrings.T("支持文本、HTML、位图与文件列表载荷", "Accepts Text, HTML, Image & File list payloads");

            MacTextStyle headStyle = theme.Typography.Subheadline with
            {
                FontSize = 12f,
                Weight = MacFontWeight.SemiBold,
                Color = ApplyElementOpacity(_isDragOver ? (theme.IsDark ? theme.AccentLight : theme.AccentDark) : theme.LabelColor),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            MacTextStyle subStyle = theme.Typography.Caption1 with
            {
                FontSize = 10.5f,
                Color = ApplyElementOpacity(theme.SecondaryLabelColor),
                Alignment = MacTextAlignment.Center,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };

            canvas.DrawText(headline, new MacRect(inner.X, iconRect.Bottom + 6f, inner.Width, 18f), headStyle);
            canvas.DrawText(subline, new MacRect(inner.X, iconRect.Bottom + 26f, inner.Width, 16f), subStyle);
        }
    }

    // =========================================================================
    // Custom Visual 9: Compact Monitor Glyph Badge for MacScreen List Rows
    // =========================================================================
    private sealed class GlyphBadgeBox : MacElement
    {
        private readonly MacIconGlyph _glyph;
        private readonly bool _highlight;

        public GlyphBadgeBox(MacIconGlyph glyph, bool highlight)
        {
            _glyph = glyph;
            _highlight = highlight;
            Width = 34f;
            Height = 34f;
            IsHitTestVisible = false;
        }

        protected override MacSize MeasureOverride(MacSize availableSize) => new(34f, 34f);

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty)
                return;

            MacTheme theme = EffectiveTheme;
            MacColor fill = _highlight
                ? theme.AccentColor.WithOpacity(theme.IsDark ? 0.24 : 0.14)
                : (theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.08) : MacColor.FromRgba(0, 0, 0, 0.05));
            MacColor fg = _highlight
                ? (theme.IsDark ? theme.AccentLight : theme.AccentColor)
                : theme.SecondaryLabelColor;

            canvas.DrawRoundRect(
                Bounds,
                new MacCornerRadius(8f),
                new MacSolidBrush(ApplyElementOpacity(fill)),
                stroke: null,
                strokeWidth: 0f,
                squircle: true);

            const float iconSize = 17f;
            var iconRect = new MacRect(
                Bounds.X + (Bounds.Width - iconSize) * 0.5f,
                Bounds.Y + (Bounds.Height - iconSize) * 0.5f,
                iconSize,
                iconSize);
            MacGlyphPaths.DrawGlyph(canvas, _glyph, iconRect, ApplyElementOpacity(fg), 1.65f);
        }
    }

    // =========================================================================
    // Custom Visual 10: MacCard Synchronizing Live AttachedWindow Before Measure
    // =========================================================================
    private sealed class AttachedWindowAwareCard : MacCard
    {
        private readonly Action _syncBeforeMeasure;

        public AttachedWindowAwareCard(string title, string subtitle, Action syncBeforeMeasure)
            : base(title, subtitle)
        {
            _syncBeforeMeasure = syncBeforeMeasure;
        }

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            _syncBeforeMeasure();
            return base.MeasureOverride(availableSize);
        }
    }
}
