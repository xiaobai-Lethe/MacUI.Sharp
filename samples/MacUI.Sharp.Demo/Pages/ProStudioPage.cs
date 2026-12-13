using System.Globalization;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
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
    public static MacElement Build(DemoContext ctx)
    {
        MacStackPanel page = DemoChrome.CreatePageRoot();

        page.Add(DemoChrome.CreatePageTitleHeader(
            DemoStrings.T("专业开发与实验性实验室", "Pro Studio & Experimental Labs"),
            DemoStrings.T(
                "macOS 神奇最小化效果（实验性）、Xcode 代码编辑器、属性检查器、SVG 矢量图标、Finder 多栏视图与三栏工作台。",
                "Experimental macOS Genie minimize/restore effect, Xcode code editor, inspector property grid, native SVG icons, Finder Miller columns, and collapsible 3-pane split workspace.")));

        page.Add(BuildExperimentalGenieCard(ctx));
        page.Add(BuildCodeEditorAndKeyRecorderCard(ctx));
        page.Add(BuildPropertyGridAndSvgStudioCard(ctx));
        page.Add(BuildCascaderAndColumnViewCard(ctx));
        page.Add(BuildSplitWorkspaceAndStatusBarCard(ctx));

        return page;
    }

    // =========================================================================
    // Section 1: Experimental Features — macOS Genie Effect & System Tray
    // =========================================================================
    private static MacElement BuildExperimentalGenieCard(DemoContext ctx)
    {
        bool syncingExp = false;

        // --- Right Column: Live MacGenieMeshCalculator S-Curve Diagram ---
        var previewWidget = new GenieCurvePreviewWidget
        {
            Height = 220f,
            Progress = 0.46f,
            Effect = ctx.MinimizeEffect == MacWindowMinimizeEffect.Scale
                ? MacWindowMinimizeEffect.Scale
                : MacWindowMinimizeEffect.Genie
        };

        var warpReadout = new MacLabel(string.Empty, MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        void RefreshWarpReadout(float p, MacWindowMinimizeEffect visualEffect)
        {
            string modeName = visualEffect == MacWindowMinimizeEffect.Scale
                ? DemoStrings.T("缩放模式 (Scale)", "Scale Effect")
                : DemoStrings.T("神奇 S 曲线 (Genie)", "Genie S-Curve");
            warpReadout.Text = DemoStrings.F(
                "形变进度 p = {0:F2} · {1} · 实时 MacGenieMeshCalculator 网格求解",
                "Warp Progress p = {0:F2} · {1} · Live MacGenieMeshCalculator Mesh",
                p,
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
            new MacTag(DemoStrings.T("实验性功能", "Experimental"), MacTagColor.Purple, icon: MacIconGlyph.Sparkles),
            new MacTag("Genie S-Curve", MacTagColor.Blue, icon: MacIconGlyph.Layers),
            new MacTag("MacTrayIcon", MacTagColor.Green, icon: MacIconGlyph.Bell));

        var expCaption = new MacLabel(
            DemoStrings.T(
                "开启实验性神奇效果后，点击标题栏黄色最小化按钮或从任务栏恢复窗口时，将通过透明分层窗口实时渲染真实的 macOS 2 阶段 S 曲线网格变形动画。",
                "When enabled, minimizing the window or restoring from the taskbar renders a real transparent S-curve triangle-mesh Genie deformation animation."),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var genieSwitch = new MacSwitch(
            ctx.MinimizeEffect != MacWindowMinimizeEffect.None,
            DemoStrings.T("开启神奇最小化/恢复效果（Genie Effect）", "Enable Genie Minimize & Restore Effect"),
            ControlSize.Regular);
        genieSwitch.SnapAnimation();

        int EffectToSegmentIndex(MacWindowMinimizeEffect effect) => effect switch
        {
            MacWindowMinimizeEffect.Genie => 1,
            MacWindowMinimizeEffect.Scale => 2,
            _ => 0
        };

        MacWindowMinimizeEffect SegmentIndexToEffect(int idx) => idx switch
        {
            1 => MacWindowMinimizeEffect.Genie,
            2 => MacWindowMinimizeEffect.Scale,
            _ => MacWindowMinimizeEffect.None
        };

        var modeLabel = new MacLabel(
            DemoStrings.T("最小化过渡效果模式", "Minimize Transition Mode"),
            MacTypographyRole.Caption1)
        {
            IsSecondary = true
        };

        var modeSeg = new MacSegmentedControl(
            DemoStrings.T("关闭", "Off"),
            DemoStrings.T("神奇效果", "Genie"),
            DemoStrings.T("缩放效果", "Scale"))
        {
            Size = ControlSize.Small,
            SelectedIndex = EffectToSegmentIndex(ctx.MinimizeEffect)
        };
        modeSeg.SnapAnimation();

        var durationLabel = new MacLabel(
            DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ctx.MinimizeEffectDurationMs),
            MacTypographyRole.Caption1)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        var durationSlider = new MacSlider(200d, 650d, ctx.MinimizeEffectDurationMs);

        var traySwitch = new MacSwitch(
            ctx.IsTrayIconVisible,
            DemoStrings.T("系统托盘图标（MacTrayIcon）", "System Tray Icon (MacTrayIcon)"),
            ControlSize.Small);
        traySwitch.SnapAnimation();

        var previewBtn = new MacPushButton(
            DemoStrings.T("立即演示神奇效果", "Preview Genie Effect"),
            MacButtonVariant.Primary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Sparkles
        };
        previewBtn.Clicked += () => ctx.PlayMinimizeEffectPreview();

        var drawerBtn = new MacPushButton(
            DemoStrings.T("打开检查器设置", "Open Settings Drawer"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Settings
        };
        drawerBtn.Clicked += () => ctx.OpenDrawer();

        var trayToastBtn = new MacPushButton(
            DemoStrings.T("发送托盘气泡通知", "Send Tray Toast"),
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
            ctx.SetMinimizeEffect(next);
        };

        modeSeg.SelectedIndexChanged += idx =>
        {
            if (syncingExp) return;
            ctx.SetMinimizeEffect(SegmentIndexToEffect(idx));
        };

        durationSlider.ValueChanged += v =>
        {
            int ms = (int)Math.Round(v);
            durationLabel.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
            if (syncingExp) return;
            ctx.SetMinimizeEffectDuration(ms);
        };

        traySwitch.Toggled += visible =>
        {
            if (syncingExp) return;
            ctx.SetTrayIconVisible(visible);
        };

        ctx.RegisterExperimentalSync((effect, ms, trayOn) =>
        {
            if (syncingExp) return;
            syncingExp = true;
            try
            {
                genieSwitch.IsOn = effect != MacWindowMinimizeEffect.None;
                modeSeg.SelectedIndex = EffectToSegmentIndex(effect);
                durationSlider.Value = MathHelper.Clamp(ms, 200, 650);
                durationLabel.Text = DemoStrings.F("动画时长：{0} ms", "Duration: {0} ms", ms);
                traySwitch.IsOn = trayOn;

                MacWindowMinimizeEffect diagramEffect = effect == MacWindowMinimizeEffect.Scale
                    ? MacWindowMinimizeEffect.Scale
                    : MacWindowMinimizeEffect.Genie;
                previewWidget.Effect = diagramEffect;
                RefreshWarpReadout(previewWidget.Progress, diagramEffect);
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
            modeSeg,
            durationLabel,
            durationSlider,
            actionRow,
            trayPill);

        return new MacCard(
            DemoStrings.T("实验性功能：神奇最小化效果与系统托盘", "Experimental Features · macOS Genie Effect & System Tray"),
            DemoStrings.T(
                "C1 连续余弦 S 曲线网格变形预览、全局窗口过渡设置与原生桌面托盘气泡通知",
                "Interactive raised-cosine S-curve mesh visualizer, live window transition controls, and native desktop tray integration"))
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
            "- `MacCodeEditor` — Xcode syntax palettes, bracket matching & search highlight\n" +
            "- `MacPropertyGrid` — Collapsible inspector categories & 7 live editors\n" +
            "- `MacSvgIcon` — Pure-C# W3C SVG `d` path parser + 26 SF presets\n\n" +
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

        var searchField = new MacSearchField(DemoStrings.T("搜索代码并高亮匹配词...", "Highlight query in code..."))
        {
            Size = ControlSize.Small,
            MinWidth = 170f
        };

        var matchChip = new DemoChrome.StatusChip(DemoStrings.T("0 匹配", "0 hits"), highlight: false);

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
                ? DemoStrings.T("搜索就绪", "Search")
                : DemoStrings.F("{0} 匹配", "{0} hits", hits);

            editorStatusLabel.Text = DemoStrings.F(
                "行 {0}, 列 {1} · 共 {2} 行 · 语言：{3} · {4}",
                "Ln {0}, Col {1} · {2} lines · Language: {3} · {4}",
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
                DemoStrings.T("快捷键录制器（MacKeyRecorder）", "Shortcut Recorders (MacKeyRecorder)"),
                MacTypographyRole.Headline),
            0,
            0);

        var macSymbolsSwitch = new MacSwitch(
            true,
            DemoStrings.T("macOS 符号键帽 (⌘⇧K)", "Mac Symbols (⌘⇧K)"),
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
                "当前快捷键：聚光灯 {0} · 构建 {1} · 切换神奇效果 {2}",
                "Active Shortcuts: Spotlight {0} · Build {1} · Toggle Genie {2}",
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

        WireRecorder(spotlightRecorder, DemoStrings.T("聚光灯搜索", "Spotlight"));
        WireRecorder(buildRecorder, DemoStrings.T("构建解决方案", "Build Solution"));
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
                DemoStrings.T("聚光灯命令面板", "Spotlight Palette"),
                DemoStrings.T("全局搜索与指令跳转", "Quick open & commands"),
                spotlightRecorder),
            0,
            0);
        recorderGrid.Add(
            MakeRecorderCard(
                DemoStrings.T("构建解决方案", "Build Solution"),
                DemoStrings.T("编译 5 个目标框架", "Compile all 5 TFMs"),
                buildRecorder),
            0,
            1);
        recorderGrid.Add(
            MakeRecorderCard(
                DemoStrings.T("切换神奇最小化", "Toggle Genie Effect"),
                DemoStrings.T("快速开关 S 曲线动画", "Toggle S-curve warp"),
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
            DemoStrings.T("MacCodeEditor · MacKeyRecorder 代码与快捷键实验室", "Xcode Code Editor & Shortcut Recorders"),
            DemoStrings.T(
                "支持 C#/JSON/SQL/XML/Markdown 语法高亮、搜索词琥珀色高亮、括号匹配与 macOS 系统级键帽录制",
                "Multi-language Xcode syntax highlighting, live amber search highlights, matching brackets, and tactile macOS keycap shortcut capture"))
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
        string activeCaption = DemoStrings.T("原生矢量图标", "Native SVG Vector");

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
        string catAsset = DemoStrings.T("矢量资源", "Vector Asset");
        string catGeometry = DemoStrings.T("几何变换", "Geometry");
        string catAppearance = DemoStrings.T("外观着色", "Appearance");

        var presetProp = new MacPropertyItem(
            key: "preset",
            displayName: DemoStrings.T("SVG 预设", "SVG Preset"),
            category: catAsset,
            kind: MacPropertyKind.Choice,
            value: activePreset,
            description: DemoStrings.T(
                "点击右侧选项胶囊在 12 个精选 SF 风格矢量预设间循环切换。",
                "Click the choice pill to cycle through 12 curated SF-style SVG vector presets."),
            choices: curatedPresets);

        var labelProp = new MacPropertyItem(
            key: "label",
            displayName: DemoStrings.T("标题标签", "Label"),
            category: catAsset,
            kind: MacPropertyKind.Text,
            value: activeCaption,
            description: DemoStrings.T(
                "点击文本框即可就地编辑右侧 SVG 展示卡片标题，按 Enter 确认。",
                "Click the inline text editor to rename the SVG preview card title live."));

        var viewBoxProp = new MacPropertyItem(
            key: "viewbox",
            displayName: "ViewBox",
            category: catAsset,
            kind: MacPropertyKind.ReadOnly,
            value: "24 × 24",
            description: DemoStrings.T(
                "标准 24×24 SVG 源矢量坐标空间，支持任意倍数 Retina 无损缩放。",
                "Standard 24×24 source SVG coordinate space scaled cleanly to any Retina DPI."),
            isReadOnly: true);

        var sizeProp = new MacPropertyItem(
            key: "size",
            displayName: DemoStrings.T("图标尺寸", "Icon Size"),
            category: catGeometry,
            kind: MacPropertyKind.Slider,
            value: activeSize,
            description: DemoStrings.T(
                "拖动滑块在 24–72 pt 范围内实时缩放矢量图标，路径永不锯齿。",
                "Drag the slider from 24 to 72 pt to scale the resolution-independent SVG icon."),
            minValue: 24f,
            maxValue: 72f,
            step: 2f,
            unit: "pt");

        var strokeWidthProp = new MacPropertyItem(
            key: "strokeWidth",
            displayName: DemoStrings.T("描边线宽", "Stroke Width"),
            category: catGeometry,
            kind: MacPropertyKind.Number,
            value: activeStrokeWidth,
            description: DemoStrings.T(
                "使用步进器在 1.0–4.0 px 之间微调矢量轮廓描边粗细。",
                "Step the vector outline thickness between 1.0 and 4.0 px in stroke mode."),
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
                "绕中心点顺时针旋转 0°–360°，实时重绘 SVG 矢量路径。",
                "Rotate clockwise around icon center from 0° to 360° with real-time redraw."),
            minValue: 0f,
            maxValue: 360f,
            step: 5f,
            unit: "°");

        var strokeModeProp = new MacPropertyItem(
            key: "strokeMode",
            displayName: DemoStrings.T("描边轮廓模式", "Stroke Outline"),
            category: catAppearance,
            kind: MacPropertyKind.Toggle,
            value: activeStrokeMode,
            description: DemoStrings.T(
                "开启为 SF Symbols 线性描边轮廓，关闭则渲染实心矢量剪影。",
                "Toggle between crisp SF-Symbols-style stroke outlines and solid filled silhouettes."));

        var tintProp = new MacPropertyItem(
            key: "tint",
            displayName: DemoStrings.T("着色颜色", "Tint Color"),
            category: catAppearance,
            kind: MacPropertyKind.Color,
            value: activeTint,
            description: DemoStrings.T(
                "点击右侧色板在 Apple 系统语义色调间切换矢量图标着重色。",
                "Click the color well to cycle through Apple system tint swatches."));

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
            DemoStrings.T("MacSvgPresets 内置矢量库（点击任意图标加载）", "MacSvgPresets Curated Gallery (Click to load)"),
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
                    DemoStrings.F("已加载 SVG 预设：{0}", "Loaded SVG Preset: {0}", presetName),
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
            DemoStrings.T("MacPropertyGrid · MacSvgIcon 属性检查器与矢量工作室", "Xcode Property Grid & Native SVG Vector Studio"),
            DemoStrings.T(
                "左侧属性检查器覆盖全部 7 种编辑器类型（Choice/Slider/Number/Toggle/Color/Text/ReadOnly），实时驱动右侧 SVG 矢量画布",
                "All 7 MacPropertyGrid editor kinds driving a live pure-C# W3C SVG vector icon studio & preset gallery"))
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
            DemoStrings.T("请选择架构模块...", "Select module..."),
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
                "当前级联路径 · 地区：{0}   |   架构：{1}",
                "Breadcrumb Selection · Region: {0}   |   Architecture: {1}",
                rText,
                aText);
        }

        regionCascader.SelectionChanged += _ => RefreshCascaderReadout();
        archCascader.SelectionChanged += _ => RefreshCascaderReadout();
        RefreshCascaderReadout();

        var regionCol = new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
            new MacLabel(
                DemoStrings.T("地区级联选择（IsSearchable = true，可输入搜索）", "Region Cascader (IsSearchable = true)"),
                MacTypographyRole.Caption1)
            { FontWeight = MacFontWeight.SemiBold },
            regionCascader);

        var archCol = new MacStackPanel(MacOrientation.Vertical, 6f).AddRange(
            new MacLabel(
                DemoStrings.T("架构模块级联（ExpandOnHover = true，悬停展开）", "Architecture Cascader (ExpandOnHover = true)"),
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
        string kTfms = DemoStrings.T("目标框架", "Target TFMs");
        string kModified = DemoStrings.T("修改日期", "Modified");

        var srcFolder = new MacColumnItem("src", "src", DemoStrings.T("核心源码目录", "Source Root"), MacIconGlyph.Folder, isFolder: true)
            .AddChild(new MacColumnItem("core", "MacUI.Sharp", DemoStrings.T("核心控件库", "Core UI Library"), MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("code-editor", "MacCodeEditor.cs", "C# Source", MacIconGlyph.Sparkles, isFolder: false, accentTag: MacColor.FromHex("#007AFF"))
                    .WithMetadata(kKind, DemoStrings.T("Xcode 代码编辑器", "Xcode Code Editor"))
                    .WithMetadata(kSize, "94 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("prop-grid", "MacPropertyGrid.cs", "C# Source", MacIconGlyph.Sliders, isFolder: false, accentTag: MacColor.FromHex("#AF52DE"))
                    .WithMetadata(kKind, DemoStrings.T("Xcode 属性检查器", "Inspector Property Grid"))
                    .WithMetadata(kSize, "68 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("svg-icon", "MacSvgIcon.cs", "C# Source", MacIconGlyph.Palette, isFolder: false, accentTag: MacColor.FromHex("#FF2D55"))
                    .WithMetadata(kKind, DemoStrings.T("W3C SVG 路径渲染器", "W3C SVG Vector Icon"))
                    .WithMetadata(kSize, "36 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("transitions", "WindowTransitions.cs", "C# Source", MacIconGlyph.Layers, isFolder: false, accentTag: MacColor.FromHex("#34C759"))
                    .WithMetadata(kKind, DemoStrings.T("神奇效果网格求解器", "Genie Mesh Solver"))
                    .WithMetadata(kSize, "19 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13")))
            .AddChild(new MacColumnItem("skia", "MacUI.Sharp.Skia", DemoStrings.T("Skia 渲染后端", "Skia Backend"), MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("sk-canvas", "SkiaMacCanvas.cs", "SkiaSharp 3", MacIconGlyph.Palette, isFolder: false, accentTag: MacColor.FromHex("#FF9500"))
                    .WithMetadata(kKind, DemoStrings.T("GPU/软件混合画布", "Hybrid GPU/CPU Canvas"))
                    .WithMetadata(kSize, "42 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-12"))
                .AddChild(new MacColumnItem("sk-genie", "SkiaGenieOverlay.cs", "Shader Pass", MacIconGlyph.Sparkles, isFolder: false, accentTag: MacColor.FromHex("#AF52DE"))
                    .WithMetadata(kKind, DemoStrings.T("透明网格变形渲染", "Transparent Mesh Warp"))
                    .WithMetadata(kSize, "24 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13")))
            .AddChild(new MacColumnItem("platform", "MacUI.Sharp.Platform", DemoStrings.T("原生宿主层", "OS Platform Hosts"), MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("tray-host", "Win32TrayIcon.cs", "Win32 API", MacIconGlyph.Bell, isFolder: false, accentTag: MacColor.FromHex("#007AFF"))
                    .WithMetadata(kKind, DemoStrings.T("系统托盘与气泡通知", "Native Tray & Toast"))
                    .WithMetadata(kSize, "18 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("x11-host", "LinuxX11Window.cs", "X11 / EGL", MacIconGlyph.Shield, isFolder: false, accentTag: MacColor.FromHex("#5AC8FA"))
                    .WithMetadata(kKind, DemoStrings.T("Linux X11 原生宿主", "Linux X11 Native Host"))
                    .WithMetadata(kSize, "31 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-12")));

        var samplesFolder = new MacColumnItem("samples", "samples", DemoStrings.T("示例应用", "Demo Apps"), MacIconGlyph.Folder, isFolder: true)
            .AddChild(new MacColumnItem("demo", "MacUI.Sharp.Demo", DemoStrings.T("14 页全量工作台", "14-Page Studio"), MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("pro-page", "ProStudioPage.cs", "Page 14", MacIconGlyph.Sparkles, isFolder: false, accentTag: MacColor.FromHex("#AF52DE"))
                    .WithMetadata(kKind, DemoStrings.T("专业与实验性实验室", "Pro & Experimental Labs"))
                    .WithMetadata(kSize, "34 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("shell", "ShowcaseWindowFactory.cs", "Studio Shell", MacIconGlyph.Overview, isFolder: false, accentTag: MacColor.FromHex("#007AFF"))
                    .WithMetadata(kKind, DemoStrings.T("工作台主窗口框架", "Studio Window Shell"))
                    .WithMetadata(kSize, "54 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13")));

        var testsFolder = new MacColumnItem("tests", "tests", DemoStrings.T("自动化测试", "Unit Tests"), MacIconGlyph.Folder, isFolder: true)
            .AddChild(new MacColumnItem("unit-tests", "MacUI.Sharp.Tests", "xUnit", MacIconGlyph.Folder, isFolder: true)
                .AddChild(new MacColumnItem("genie-tests", "GenieMeshCalculatorTests.cs", "xUnit Suite", MacIconGlyph.Check, isFolder: false, accentTag: MacColor.FromHex("#34C759"))
                    .WithMetadata(kKind, DemoStrings.T("神奇效果数学单元测试", "Genie Math Tests"))
                    .WithMetadata(kSize, "16 KB")
                    .WithMetadata(kTfms, "net48; net8–11")
                    .WithMetadata(kModified, "2026-12-13"))
                .AddChild(new MacColumnItem("ctrl-tests", "ProControlsTests.cs", "xUnit Suite", MacIconGlyph.Check, isFolder: false, accentTag: MacColor.FromHex("#34C759"))
                    .WithMetadata(kKind, DemoStrings.T("全控件交互测试集", "Controls Test Suite"))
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
                finderPathLabel.Text = DemoStrings.T("Finder 路径：根目录", "Finder Path: /");
                return;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < path.Count; i++)
            {
                if (i > 0) sb.Append(" / ");
                sb.Append(path[i].Title);
            }

            finderPathLabel.Text = DemoStrings.F("Finder 路径：{0}", "Finder Path: {0}", sb.ToString());
        }

        RefreshFinderPath(columnView.SelectedPath);

        columnView.SelectionChanged += RefreshFinderPath;
        columnView.ItemActivated += item =>
            ctx.ToastManager.Success(DemoStrings.F("已打开文件：{0}", "Opened file: {0}", item.Title), 2.0);

        var previewToggle = new MacSwitch(
            true,
            DemoStrings.T("右侧预览检查器", "Preview Column"),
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
            DemoStrings.T("MacCascader · MacColumnView 多级联与 Finder 多栏浏览器", "Finder Miller Columns & Multi-Level Cascader"),
            DemoStrings.T(
                "双模式多级联下拉选择器（实时搜索 / 悬停展开），以及带右侧元信息预览栏的原生 Finder 三栏视图",
                "Searchable & hover-expanding MacCascader dropdowns paired with an interactive Finder NSBrowser column view"))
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
            DemoStrings.T("神奇效果 S 曲线架构蓝图", "Genie S-Curve Architecture Blueprint"),
            MacTypographyRole.Callout)
        {
            FontWeight = MacFontWeight.SemiBold
        };

        var scrollCoordChip = new DemoChrome.StatusChip("X: 0  Y: 0", highlight: true);

        var blueprintCanvas = new BlueprintCanvasBox
        {
            ActiveTitle = DemoStrings.T("MacUI.Sharp 网格蓝图", "MacUI.Sharp Mesh Blueprint"),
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
            .AddItem(new MacListItem("genie", DemoStrings.T("神奇 S 曲线网格", "Genie S-Curve Mesh"), DemoStrings.T("24×32 顶点变形", "24×32 tessellation"), "360ms", MacIconGlyph.Sparkles))
            .AddItem(new MacListItem("glass", DemoStrings.T("液态玻璃折射管线", "Liquid Glass Optics"), DemoStrings.T("高斯模糊 + 高光边", "Blur + specular rim"), "26.0", MacIconGlyph.Layers))
            .AddItem(new MacListItem("scroll", DemoStrings.T("双向平滑滚动视口", "Bidirectional Scroll"), DemoStrings.T("指数阻尼 + 双滚动条", "Smooth damping + XY"), "120Hz", MacIconGlyph.Sliders))
            .AddItem(new MacListItem("net48", DemoStrings.T("五框架兼容矩阵", "5-TFM Matrix"), "net48 – net11.0", "0 warn", MacIconGlyph.Check));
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
                new MacLabel(DemoStrings.T("工作项列表", "ITEMS"), MacTypographyRole.Caption2)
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
            .AddItem(new MacListItem("workspace", DemoStrings.T("核心工作区", "Workspace"), null, "12", MacIconGlyph.Folder))
            .AddItem(new MacListItem("shaders", DemoStrings.T("着色器", "Shaders"), null, "3", MacIconGlyph.Palette))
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
            ActivityText = DemoStrings.T("正在构建 5 个框架...", "Building 5 TFMs...")
        };

        statusBar
            .AddLeftItem(
                "branch",
                "main",
                MacIconGlyph.Layers,
                statusDotColor: MacColor.FromHex("#34C759"),
                onClick: () => ctx.ToastManager.Show(DemoStrings.T("Git 分支：main（工作树干净）", "Git Branch: main (clean working tree)"), MacAlertSeverity.Info, 2.0),
                tooltip: DemoStrings.T("当前 Git 分支", "Active Git branch"))
            .AddLeftItem(
                "diag",
                DemoStrings.T("0 警告 · 0 错误", "0 Warnings · 0 Errors"),
                MacIconGlyph.Check,
                onClick: () => ctx.ToastManager.Success(DemoStrings.T("全量 5 TFM 构建诊断通过，零警告零错误。", "All 5 TFM diagnostics passed with 0 warnings."), 2.2))
            .AddCenterItem(
                "controls",
                DemoStrings.T("MacUI.Sharp · 125 控件", "MacUI.Sharp · 125 Controls"),
                MacIconGlyph.Sparkles)
            .AddRightItem(
                "encoding",
                "UTF-8",
                onClick: () => ctx.ToastManager.Show(DemoStrings.T("文件编码：UTF-8（无 BOM）", "File Encoding: UTF-8 (No BOM)"), MacAlertSeverity.Info, 1.8))
            .AddRightItem(
                "eol",
                "LF",
                onClick: () => ctx.ToastManager.Show(DemoStrings.T("行尾序列：LF (Unix/macOS)", "Line Endings: LF (Unix/macOS)"), MacAlertSeverity.Info, 1.8));

        folderList.SelectionChanged += folder =>
        {
            if (folder == null) return;
            statusBar.UpdateItemText(
                "controls",
                DemoStrings.F("MacUI.Sharp · {0} · 125 控件", "MacUI.Sharp · {0} · 125 Controls", folder.Title));
        };

        // --- Top Workspace Toolbar ---
        var toggleLeadingBtn = new MacPushButton(
            DemoStrings.T("折叠/展开左侧栏", "Toggle Leading"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Overview
        };
        toggleLeadingBtn.Clicked += () => splitView.ToggleLeading();

        var toggleMiddleBtn = new MacPushButton(
            DemoStrings.T("折叠/展开中间栏", "Toggle Middle"),
            MacButtonVariant.Secondary,
            ControlSize.Small)
        {
            Icon = MacIconGlyph.Layers
        };
        toggleMiddleBtn.Clicked += () => splitView.ToggleMiddle();

        var busySwitch = new MacSwitch(
            false,
            DemoStrings.T("状态栏忙碌态 (IsBusy)", "Status Busy (IsBusy)"),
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
                "独立水平 MacScrollBar · 水平平移：{0:0} px · 画布缩放：{1}%",
                "Standalone Horizontal MacScrollBar · Pan X: {0:0} px · Zoom: {1}%",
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
            DemoStrings.T("MacSplitView · 双向 MacScrollViewer · 水平 MacScrollBar · MacStatusBar", "Collapsible 3-Pane Workspace, Bidirectional Scroll & Status Bar"),
            DemoStrings.T(
                "拖动分隔线或点击上方按钮体验弹簧折叠三栏工作区，右侧蓝图支持横纵双向平滑滚动并与底部缩放栏及独立水平滚动条实时联动",
                "Spring-collapsible 3-pane MacSplitView, smooth XY MacScrollViewer blueprint canvas, standalone horizontal MacScrollBar, and docked MacStatusBar"))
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

            // 5. Render real MacGenieMeshCalculator warped geometry!
            float opacity = MacGenieMeshCalculator.EvaluateOpacity(_effect, _progress);

            if (_effect == MacWindowMinimizeEffect.Scale)
            {
                RenderScalePreview(canvas, sourceRect, targetDockRect, opacity);
            }
            else
            {
                RenderGenieMeshPreview(canvas, sourceRect, targetDockRect, opacity);
            }

            // 6. Top-right live telemetry badge
            string badgeText = string.Format(
                CultureInfo.InvariantCulture,
                "{0} · p={1:F2}",
                _effect == MacWindowMinimizeEffect.Scale ? "Scale" : "Genie",
                _progress);
            MacRect badgeRect = new(Bounds.Right - 96f, menuBar.Bottom + 7f, 86f, 20f);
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

        private void RenderScalePreview(IMacCanvas canvas, MacRect src, MacRect dst, float opacity)
        {
            MacRect scaled = MacGenieMeshCalculator.EvaluateScaleRect(src, dst, _progress);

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

        private void RenderGenieMeshPreview(IMacCanvas canvas, MacRect src, MacRect dst, float opacity)
        {
            const int cols = 8;
            const int rows = 14;

            // 1. Build closed outer silhouette polygon via MacGenieMeshCalculator.EvaluateGeniePoint
            var silhouette = new MacVectorPath();
            MacPoint p0 = MacGenieMeshCalculator.EvaluateGeniePoint(0f, 0f, _progress, src, dst, MacDockEdge.Bottom);
            silhouette.MoveTo(p0.X, p0.Y);

            // Top edge left -> right
            for (int c = 1; c <= cols; c++)
            {
                MacPoint pt = MacGenieMeshCalculator.EvaluateGeniePoint(c / (float)cols, 0f, _progress, src, dst, MacDockEdge.Bottom);
                silhouette.LineTo(pt.X, pt.Y);
            }
            // Right S-curve edge top -> bottom
            for (int r = 1; r <= rows; r++)
            {
                MacPoint pt = MacGenieMeshCalculator.EvaluateGeniePoint(1f, r / (float)rows, _progress, src, dst, MacDockEdge.Bottom);
                silhouette.LineTo(pt.X, pt.Y);
            }
            // Bottom edge right -> left
            for (int c = cols - 1; c >= 0; c--)
            {
                MacPoint pt = MacGenieMeshCalculator.EvaluateGeniePoint(c / (float)cols, 1f, _progress, src, dst, MacDockEdge.Bottom);
                silhouette.LineTo(pt.X, pt.Y);
            }
            // Left S-curve edge bottom -> top
            for (int r = rows - 1; r >= 1; r--)
            {
                MacPoint pt = MacGenieMeshCalculator.EvaluateGeniePoint(0f, r / (float)rows, _progress, src, dst, MacDockEdge.Bottom);
                silhouette.LineTo(pt.X, pt.Y);
            }
            silhouette.Close();

            var glassFill = MacLinearGradientBrush.Vertical(
                MacColor.FromRgba(96, 186, 255, 0.44 * opacity),
                MacColor.FromRgba(168, 120, 255, 0.28 * opacity));
            canvas.DrawPath(silhouette, glassFill, stroke: null, strokeWidth: 0f);

            // 2. Warped miniature titlebar band (v = 0 .. 0.18)
            var titleBand = new MacVectorPath();
            MacPoint tbStart = MacGenieMeshCalculator.EvaluateGeniePoint(0f, 0f, _progress, src, dst, MacDockEdge.Bottom);
            MacPoint tbTopRight = MacGenieMeshCalculator.EvaluateGeniePoint(1f, 0f, _progress, src, dst, MacDockEdge.Bottom);
            MacPoint tbBotRight = MacGenieMeshCalculator.EvaluateGeniePoint(1f, 0.18f, _progress, src, dst, MacDockEdge.Bottom);
            MacPoint tbBotLeft = MacGenieMeshCalculator.EvaluateGeniePoint(0f, 0.18f, _progress, src, dst, MacDockEdge.Bottom);
            titleBand
                .MoveTo(tbStart.X, tbStart.Y)
                .LineTo(tbTopRight.X, tbTopRight.Y)
                .LineTo(tbBotRight.X, tbBotRight.Y)
                .LineTo(tbBotLeft.X, tbBotLeft.Y)
                .Close();
            canvas.DrawPath(titleBand, new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.20 * opacity)));

            // 3. Interior S-curve mesh grid lines (vertical iso-columns & horizontal iso-rows)
            MacColor meshStroke = MacColor.FromRgba(186, 230, 253, 0.48 * opacity);
            for (int c = 1; c < cols; c++)
            {
                float u = c / (float)cols;
                var colPath = new MacVectorPath();
                for (int r = 0; r <= rows; r++)
                {
                    MacPoint pt = MacGenieMeshCalculator.EvaluateGeniePoint(u, r / (float)rows, _progress, src, dst, MacDockEdge.Bottom);
                    if (r == 0) colPath.MoveTo(pt.X, pt.Y);
                    else colPath.LineTo(pt.X, pt.Y);
                }
                canvas.DrawPath(colPath, fill: null, stroke: meshStroke, strokeWidth: 0.75f);
            }

            for (int r = 1; r < rows; r += 2)
            {
                float v = r / (float)rows;
                MacPoint left = MacGenieMeshCalculator.EvaluateGeniePoint(0f, v, _progress, src, dst, MacDockEdge.Bottom);
                MacPoint right = MacGenieMeshCalculator.EvaluateGeniePoint(1f, v, _progress, src, dst, MacDockEdge.Bottom);
                canvas.DrawLine(left, right, meshStroke, 0.70f, roundCap: false);
            }

            // 4. Outer crisp specular glass silhouette stroke
            canvas.DrawPath(
                silhouette,
                fill: null,
                stroke: MacColor.FromRgba(224, 242, 254, 0.90 * opacity),
                strokeWidth: 1.3f,
                roundCap: true);

            // 5. Warped miniature red / amber / green traffic lights
            MacPoint rowL = MacGenieMeshCalculator.EvaluateGeniePoint(0f, 0.09f, _progress, src, dst, MacDockEdge.Bottom);
            MacPoint rowR = MacGenieMeshCalculator.EvaluateGeniePoint(1f, 0.09f, _progress, src, dst, MacDockEdge.Bottom);
            float rowSpan = Math.Max(0f, rowR.X - rowL.X);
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
                    MacPoint pt = MacGenieMeshCalculator.EvaluateGeniePoint(uPositions[i], 0.09f, _progress, src, dst, MacDockEdge.Bottom);
                    canvas.DrawEllipse(
                        new MacRect(pt.X - dotD * 0.5f, pt.Y - dotD * 0.5f, dotD, dotD),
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
                string.Format(CultureInfo.InvariantCulture, "680 × 340 DIP · Zoom {0}% · Smooth XY", _zoomPercent),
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
                DemoStrings.T("右下视口节点 · 区域 D2", "Bottom-Right Node · Zone D2"),
                new MacRect(rightNode.X + 14f, rightNode.Y + 18f, rightNode.Width - 28f, 20f),
                titleStyle);
            canvas.DrawText(
                DemoStrings.T("按住 Shift+滚轮或拖动底部水平滚动条", "Shift+Wheel or drag horizontal bar"),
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
}
