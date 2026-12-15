using System.Globalization;
using System.IO;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Demo.Pages;

public static partial class ProStudioPage
{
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
}
