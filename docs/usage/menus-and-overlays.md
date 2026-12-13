# 菜单、选择器、高级输入与浮层通知指南

本文档详细介绍 **MacUI.Sharp** 桌面交互套件的完整用法，涵盖原生 macOS 风格的右键上下文菜单（`MacContextMenu`）、顶部应用菜单栏（`MacMenuBar`）、带方向箭头的气泡卡片（`MacPopover` / `MacPopup`）、Spotlight `⌘K` 命令面板（`MacCommandPalette`）、全系列选择器（`MacPopUpButton` / `MacComboBox` / `MacEditableComboBox` / `MacAutoCompleteBox` / `MacMultiSelect` / `MacTagInput` / `MacCheckBoxList` / `MacTransfer`）、带剪贴板与撤销重做的多行编辑器与高级输入控件（`MacTextField` / `MacTextArea` / `MacNumericUpDown` / `MacOtpInput` / `MacFileUploadDragger` / `MacSearchHighlightText` / `MacSelectableText`），以及全套通知与浮层组件（`MacToastManager` / `MacNotificationCenter` / `MacDrawer` / `MacTourOverlay`）。

所有控件均遵循 Apple macOS Sequoia & Liquid Glass 视觉语言，内置 Squircle 超椭圆圆角、多层投影、毛玻璃高光边缘与 RK4 弹簧物理动画，并在 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`（Windows / Linux）下行为完全一致。

---

## 目录

1. [上下文菜单：`MacContextMenu` 与 `MacMenuItem`](#_1-上下文菜单-maccontextmenu-与-macmenuitem)
2. [顶部菜单栏：`MacMenuBar`](#_2-顶部菜单栏-macmenubar)
3. [气泡卡片与轻量浮层：`MacPopover` 与 `MacPopup`](#_3-气泡卡片与轻量浮层-macpopover-与-macpopup)
4. [Spotlight `⌘K` 命令面板：`MacCommandPalette`](#_4-spotlight-⌘k-命令面板-maccommandpalette)
5. [选择器家族：`MacPopUpButton`、`MacMultiSelect`、`MacTransfer` 等](#_5-选择器家族-macpopupbutton、macmultiselect、mactransfer-等)
6. [高级文本与表单输入：`MacTextArea`、`MacTextField` 剪贴板与撤销/重做](#_6-高级文本与表单输入-mactextarea、mactextfield-剪贴板与撤销-重做)
7. [顶部胶囊轻提示：`MacToastManager`](#_7-顶部胶囊轻提示-mactoastmanager)
8. [右上角通知中心：`MacNotificationCenter`](#_8-右上角通知中心-macnotificationcenter)
9. [四边滑出抽屉：`MacDrawer`](#_9-四边滑出抽屉-macdrawer)
10. [聚光灯新手引导：`MacTourOverlay`](#_10-聚光灯新手引导-mactouroverlay)

---

## 整体浮层与交互架构

```mermaid
flowchart TB
    Root["MacWindowRoot<br/>Clipboard / FocusManager / AnimationClock"]
    Root --> MenuBar["MacMenuBar / 内容区控件树"]
    Root --> PopupLayer["MacPopupLayer (Z-Order 堆栈)"]
    PopupLayer --> Ctx["MacContextMenu<br/>支持多级嵌套子菜单"]
    PopupLayer --> Pop["MacPopover / MacPopup<br/>边缘翻转 & 方向箭头"]
    PopupLayer --> Cmd["MacCommandPalette (⌘K)<br/>实时模糊搜索"]
    PopupLayer --> Drop["MacPopUpButton / MacMultiSelect<br/>MacEditableComboBox / MacAutoCompleteBox"]
    Root --> Overlays["窗口级叠加层"]
    Overlays --> Toast["MacToastManager (顶部居中胶囊)"]
    Overlays --> Notif["MacNotificationCenter (右上角通知卡)"]
    Overlays --> Drawer["MacDrawer (左/右/上/下弹簧抽屉)"]
    Overlays --> Tour["MacTourOverlay (四矩形挖空聚光灯)"]
```

---

## 1. 上下文菜单：`MacContextMenu` 与 `MacMenuItem`

`MacContextMenu` 托管于 `MacPopupLayer` 中，还原了 macOS 原生毛玻璃菜单、勾选标记（`IsChecked`）、SF 风格图标、右侧快捷键提示（`ShortcutText`）、危险红色项（`IsDestructive`）、分割线以及**任意深度的级联子菜单（`SubItems`）**。

- **键盘导航**：`Up` / `Down` 自动跳过分割线与禁用项并循环，`Home` / `End` 跳至首尾，`Right` 展开子菜单，`Left` 关闭当前子菜单，`Enter` / `Space` 执行选中项，`Escape` 关闭菜单。
- **级联关闭与事件冒泡**：在子菜单中触发叶子项后，会自动关闭整条菜单链，并同时触发单项 `OnClick` 与根菜单的 `ItemInvoked` 事件。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var root = new MacWindowRoot();

var contextMenu = new MacContextMenu();
contextMenu.AddItem("拷贝", () => Console.WriteLine("拷贝选中内容"), shortcutText: "⌘C", icon: MacIconGlyph.Layers);
contextMenu.AddItem("显示隐藏文件", () => Console.WriteLine("切换显示"), isChecked: true);
contextMenu.AddSeparator();
contextMenu.AddItem(MacMenuItem.Submenu("导出为", new[]
{
    MacMenuItem.Action("PDF 文档", () => Console.WriteLine("导出 PDF"), shortcutText: "⇧⌘E"),
    MacMenuItem.Action("高分辨率 PNG", () => Console.WriteLine("导出 PNG"))
}, icon: MacIconGlyph.Sparkles));
contextMenu.AddSeparator();
contextMenu.AddItem("移到废纸篓", () => Console.WriteLine("删除文件"), shortcutText: "⌘⌫", isDestructive: true);

contextMenu.ItemInvoked += item => Console.WriteLine($"已执行菜单项: {item.Title}");

// 方式 A：直接在指定的 MacPopupLayer 坐标弹出
contextMenu.Show(root.PopupLayer, new MacPoint(240f, 180f));

// 方式 B：在任意子控件右键回调中自动解析所属 MacWindowRoot 的 PopupLayer
// contextMenu.ShowFor(targetControl, pointerArgs.Position);
```

---

## 2. 顶部菜单栏：`MacMenuBar`

`MacMenuBar` 提供经典 `28 DIP` 高度的 macOS 顶部菜单栏，支持应用名粗体菜单（`IsAppMenu = true`）、点击展开 `MacContextMenu` 下拉菜单、**展开状态下悬停相邻菜单标题即时切换**（原生 macOS 体验）以及 `Left` / `Right` / `Escape` 键盘切换与关闭。

```csharp
using MacUI.Sharp.Controls;

var root = new MacWindowRoot();

var menuBar = new MacMenuBar
{
    PopupLayer = root.PopupLayer // 挂入 MacWindowRoot 树后也可省略，会自动解析
};

menuBar.AddMenu(new MacMenuBarItem("MacUI Studio", new[]
{
    MacMenuItem.Action("关于 MacUI Studio"),
    MacMenuItem.Separator(),
    MacMenuItem.Action("系统设置…", shortcutText: "⌘,"),
    MacMenuItem.Action("退出", shortcutText: "⌘Q")
}, isAppMenu: true));

menuBar.AddMenu("文件", new[]
{
    MacMenuItem.Action("新建窗口", () => Console.WriteLine("新建窗口"), shortcutText: "⌘N"),
    MacMenuItem.Action("打开…", () => Console.WriteLine("打开文件"), shortcutText: "⌘O"),
    MacMenuItem.Separator(),
    MacMenuItem.Action("关闭标签页", shortcutText: "⌘W")
});

menuBar.AddMenu("编辑", new[]
{
    MacMenuItem.Action("撤销", shortcutText: "⌘Z"),
    MacMenuItem.Action("重做", shortcutText: "⇧⌘Z"),
    MacMenuItem.Separator(),
    MacMenuItem.Action("全选", shortcutText: "⌘A")
});

menuBar.ItemInvoked += item => Console.WriteLine($"菜单栏触发: {item.Title}");
menuBar.ActiveMenuChanged += idx => Console.WriteLine($"当前展开菜单索引: {idx}");

// 程序化打开“文件”菜单或关闭当前菜单
menuBar.OpenMenu(1);
menuBar.CloseActiveMenu();
```

---

## 3. 气泡卡片与轻量浮层：`MacPopover` 与 `MacPopup`

### 3.1 `MacPopover`（带方向箭头）

`MacPopover` 还原 macOS `NSPopover`，在毛玻璃 Squircle 气泡外缘无缝绘制指向锚点元素的方向箭头（Beak）。当锚点贴近视口边缘时，`MacPopupLayer` 会自动翻转落位（例如 `BottomCenter` 翻转为 `TopCenter`），箭头也会自动根据 `ResolvedPlacement` 切换朝向。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

var root = new MacWindowRoot();
var infoButton = new MacPushButton("色彩配置") { Width = 110f, Height = 30f };

var popoverBody = new MacStackPanel(MacOrientation.Vertical, spacing: 8f)
    .AddRange(
        new MacLabel("当前显示器已启用 Display P3 广色域。"),
        new MacSwitch(isOn: true));

var popover = new MacPopover(title: "显示配置文件", content: popoverBody)
{
    Subtitle = "Liquid Glass 校准预设",
    Placement = MacPopupPlacement.BottomCenter,
    ShowArrow = true,
    ArrowSize = 10f,
    Offset = 4f,
    LightDismiss = true,
    CloseOnEscape = true
};

popover.Opened += () => Console.WriteLine($"气泡已打开，实际落位: {popover.ResolvedPlacement}");
popover.Closed += () => Console.WriteLine("气泡已关闭");

infoButton.Clicked += () => popover.Open(infoButton);
```

### 3.2 `MacPopup`（无箭头轻量浮层容器）

当你不需要方向箭头、仅需一个带毛玻璃、阴影和自动轻关闭能力的通用浮层容器时，可以直接使用 `MacPopup`：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;

var quickPopup = new MacPopup(new MacLabel("自定义轻量浮层内容"))
{
    Placement = MacPopupPlacement.BottomStart,
    Offset = 6f,
    LightDismiss = true,
    CloseOnEscape = true
};

// 锚定到按钮底部打开（自动通过 MacWindowRoot.FindFor 解析 PopupLayer）
quickPopup.Open(anchorButton);
```

---

## 4. Spotlight `⌘K` 命令面板：`MacCommandPalette`

`MacCommandPalette` 还原 Apple Spotlight 与现代 IDE `⌘K` 快速命令面板，内置 6 级相关度打分排序引擎（精确匹配 > 标题前缀 > 单词边界子串 > 分类子串 > 标题模糊子序列 > 标题+分类联合模糊匹配）。

- **快捷操作**：直接键入实时过滤（例如输入 `"tdm"` 可模糊匹配 `"Toggle Dark Mode"`），`Up` / `Down` / `PageUp` / `PageDown` 移动高亮，`Enter` 或鼠标点击执行当前项并自动关闭，`Escape` 取消并触发 `DismissRequested`。

```csharp
using MacUI.Sharp.Controls;

var root = new MacWindowRoot();

var palette = new MacCommandPalette(new[]
{
    new MacCommandPaletteItem(
        Id: "new-file",
        Title: "New File",
        Category: "File",
        Shortcut: "⌘N",
        Icon: MacIconGlyph.Plus,
        Execute: () => Console.WriteLine("创建新文件")),
    new MacCommandPaletteItem(
        Id: "toggle-theme",
        Title: "Toggle Dark Mode",
        Category: "Appearance",
        Shortcut: "⇧⌘D",
        Icon: MacIconGlyph.Sparkles,
        Execute: () => Console.WriteLine("切换深色/浅色主题")),
    new MacCommandPaletteItem(
        Id: "open-settings",
        Title: "Open System Settings",
        Category: "Preferences",
        Shortcut: "⌘,",
        Icon: MacIconGlyph.Settings,
        Execute: () => Console.WriteLine("打开系统设置"))
})
{
    Placeholder = "搜索命令或功能…",
    EmptyStateText = "未找到匹配的命令",
    MaxVisibleResults = 7,
    ShowFooterHints = true
};

palette.ItemExecuted += item => Console.WriteLine($"命令面板执行: {item.Id}");
palette.DismissRequested += () => Console.WriteLine("命令面板已关闭");

// 绑定全局 ⌘K / Ctrl+K 后在 PopupLayer 居中上方弹出
palette.Open(root.PopupLayer);
```

---

## 5. 选择器家族：`MacPopUpButton`、`MacMultiSelect`、`MacTransfer` 等

所有选择器共享统一的 `MacSelectOption(Value, Label, Group, Icon, IsEnabled)` 数据模型与毛玻璃下拉菜单面板。

### 5.1 `MacPopUpButton` 与 `MacComboBox`

- `MacPopUpButton` 默认采用 Apple 标志性的蓝色双箭头胶囊（`MacPopUpIndicatorStyle.DoubleChevronCapsule`）；
- `MacComboBox` 继承自 `MacPopUpButton`，默认采用经典下拉单箭头胶囊（`SingleChevronCapsule`）；
- 两者均支持分组标题（`Group`）、禁用项跳过、首字母快跳和键盘 `Space` / `Up` / `Down` / `Enter` / `Escape` 导航。

```csharp
using MacUI.Sharp.Controls;

var regionPicker = new MacPopUpButton("选择区域")
    .AddItem("cn", "中国大陆", group: "亚太地区", icon: MacIconGlyph.Overview)
    .AddItem("jp", "日本", group: "亚太地区")
    .AddItem("us", "美国", group: "北美地区")
    .AddItem("legacy", "已下线节点", group: "北美地区", isEnabled: false);

regionPicker.SelectionChanged += opt =>
    Console.WriteLine($"已选择: {opt?.Label} ({opt?.Value})");

regionPicker.SelectedValue = "cn";

// 经典下拉单箭头样式
var backendCombo = new MacComboBox("选择渲染后端")
    .AddItem("skia", "Skia GPU")
    .AddItem("sw", "Software Fallback");
```

### 5.2 `MacEditableComboBox`、`MacAutoCompleteBox` 与 `MacTagInput`

```csharp
using MacUI.Sharp.Controls;

// 1. 可编辑下拉框：既支持自由输入，也支持键入实时过滤候选列表
var fontCombo = new MacEditableComboBox("输入或选择字体")
    .AddItem("sf", "SF Pro Display")
    .AddItem("sfmono", "SF Mono")
    .AddItem("menlo", "Menlo");
fontCombo.FilterOnType = true;
fontCombo.Submitted += text => Console.WriteLine($"提交自定义文本: {text}");

// 2. Spotlight 风格自动补全搜索框（前缀匹配优先于中间子串匹配）
var cityAuto = new MacAutoCompleteBox("搜索城市…")
{
    MaxSuggestions = 6,
    MinimumPrefixLength = 1
}.AddItems(new[] { "Shanghai", "Shenzhen", "San Francisco", "Singapore" });
cityAuto.ItemSelected += city => Console.WriteLine($"自动补全选中: {city}");

// 3. NSTokenField 风格标签输入：Enter 或逗号 "," 提交，空输入按 Backspace 删除最后一个标签
var tagInput = new MacTagInput("输入标签后按回车或逗号…")
{
    AllowDuplicates = false,
    MaxTags = 8,
    TagColor = MacTagColor.Blue
};
tagInput.TagsChanged += tags => Console.WriteLine($"当前标签: {string.Join(", ", tags)}");
```

### 5.3 `MacMultiSelect`（多选标签胶囊）

`MacMultiSelect` 在输入框内展示可关闭的彩色标签胶囊，超出 `MaxVisibleTags` 时自动折叠为 `+N` 溢出口袋，点击后在 `MacPopupLayer` 中展开带原生复选框的多选菜单。

```csharp
using MacUI.Sharp.Controls;

var tfmSelect = new MacMultiSelect("选择目标框架…")
{
    MaxVisibleTags = 3,
    ShowClearButton = true,
    TagColor = MacTagColor.Accent
}
    .AddItem("net48", ".NET Framework 4.8")
    .AddItem("net8", ".NET 8")
    .AddItem("net9", ".NET 9")
    .AddItem("net10", ".NET 10")
    .AddItem("net11", ".NET 11");

tfmSelect.SelectionChanged += values =>
    Console.WriteLine($"已选框架 ({values.Count}): {string.Join(", ", values)}");

tfmSelect.ToggleValue("net48");
tfmSelect.ToggleValue("net8");
tfmSelect.ToggleValue("net11");
// 一键清空：tfmSelect.ClearSelection();
```

### 5.4 `MacCheckBoxList` 与 `MacTransfer`（双栏穿梭框）

```csharp
using MacUI.Sharp.Controls;

// 1. Finder 风格多选复选框列表（支持三态“全选”顶栏与斑马纹）
var featureList = new MacCheckBoxList { ShowSelectAll = true }
    .AddItem("glass", "Liquid Glass 材质", "开启实时背景模糊与高光边缘")
    .AddItem("spring", "RK4 弹簧动画", "开启 120Hz 物理插值")
    .AddItem("a11y", "高对比度边框", "增强可访问性轮廓");

featureList.CheckedChanged += checkedIds =>
    Console.WriteLine($"已勾选 {checkedIds.Count} 项");
featureList.SelectAll();

// 2. 双栏穿梭框：内置左右搜索过滤、三态全选计数头与双向移动按钮
var pluginTransfer = new MacTransfer("可用插件", "已启用插件")
{
    ShowSearch = true,
    SearchPlaceholder = "过滤插件…"
};

pluginTransfer.SetSourceItems(new[]
{
    new MacSelectOption("git", "Git 集成"),
    new MacSelectOption("docker", "Docker 工具箱"),
    new MacSelectOption("lsp", "C# 语言服务")
});
pluginTransfer.SetTargetItems(new[]
{
    new MacSelectOption("theme", "Liquid Glass 主题")
});

pluginTransfer.Transferred += (src, tgt) =>
    Console.WriteLine($"穿梭完成：左侧 {src.Count} 项，右侧 {tgt.Count} 项");

// 程序化勾选并向右移动
pluginTransfer.ToggleSourceChecked("git");
pluginTransfer.MoveCheckedToTarget();
```

---

## 6. 高级文本与表单输入：`MacTextArea`、`MacTextField` 剪贴板与撤销/重做

### 6.1 升级版 `MacTextField` 与 `MacTextArea`

`MacTextField`（单行）与 `MacTextArea`（多行编辑器）均集成了 `MacTextSelection`、`MacUndoRedoStack<string>`、`IMacClipboard`（自动解析 `MacWindowRoot.Clipboard`，在无头测试中默认使用 `InMemoryClipboard`）以及 `MacValidationResult` 红色校验错误光晕与底部错误提示文本。

| 快捷键 | 功能 |
| :--- | :--- |
| `Ctrl/⌘ + A` | 全选文本 |
| `Ctrl/⌘ + C` / `X` / `V` | 拷贝 / 剪切 / 粘贴（通过 `IMacClipboard`） |
| `Ctrl/⌘ + Z` | 撤销编辑（最多保留 100 步历史快照） |
| `Ctrl/⌘ + Y` 或 `Shift + Ctrl/⌘ + Z` | 重做编辑 |
| `Shift + 方向键 / Home / End` | 按字符或整行扩展选区 |
| 双击 / 三击鼠标 | 选中当前单词 / 选中整行或全部文本 |

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;

var root = new MacWindowRoot
{
    Clipboard = new InMemoryClipboard() // 桌面宿主挂载后会自动替换为原生系统剪贴板
};

// 单行输入框：支持选区高亮、剪贴板、撤销重做与红色错误校验光晕
var emailField = new MacTextField("name@example.com")
{
    Text = "invalid-email",
    Validation = MacValidationResult.Error("请输入有效的电子邮箱地址")
};

// 多行代码/备忘录编辑器：支持软换行、Xcode 风格行号槽、滚轮滚动与只读模式
var notesEditor = new MacTextArea("在此输入多行内容…")
{
    ShowLineNumbers = true,
    WordWrap = true,
    FontSize = 13f,
    Text = "第一行：支持 Enter 换行与 Up/Down 跨行移动\n第二行：支持 Ctrl/⌘+Z 撤销与 Ctrl/⌘+C/V 剪贴板"
};

notesEditor.TextChanged += text =>
    Console.WriteLine($"行数: {notesEditor.LineCount}, 可撤销: {notesEditor.CanUndo}");
```

### 6.2 专项高级输入与高亮文本控件

```csharp
using MacUI.Sharp.Controls;

// 1. 数值步进输入框（内嵌 MacStepper，支持前缀、后缀、小数位与区间钳制）
var priceInput = new MacNumericUpDown(value: 99.5, minimum: 0, maximum: 9999, step: 0.5, decimalPlaces: 2)
{
    Prefix = "¥",
    Suffix = " CNY"
};

// 2. Apple ID 2FA 风格 6 位验证码输入（自动 3-3 分组、自动跳格、退格回退、剪贴板整码粘贴）
var otpInput = new MacOtpInput(length: 6) { DigitsOnly = true, IsMasked = false };
otpInput.Completed += code => Console.WriteLine($"验证码输入完成: {code}");

// 3. 虚线毛玻璃拖拽文件上传区（支持后缀过滤与下方可关闭文件胶囊）
var uploader = new MacFileUploadDragger("将文件拖放到此处，或点击浏览", "支持 PNG、PDF 与文档")
{
    AcceptedExtensions = new[] { ".png", ".pdf" }
};
uploader.BrowseClicked += () => Console.WriteLine("打开原生文件选择对话框");
uploader.AddFiles(new[] { "/Users/dev/design.png", "/Users/dev/spec.pdf" });

// 4. macOS 查找黄色高亮文本（Light #FFE500 / Dark #D4A100）
var highlighted = new MacSearchHighlightText(
    text: "macOS Liquid Glass 让桌面控件通透如玻璃。",
    highlightQuery: "Liquid Glass");
Console.WriteLine($"匹配次数: {highlighted.MatchCount}");

// 5. 可选可复制只读文本标签（支持鼠标拖选、Ctrl/⌘+A 与 Ctrl/⌘+C）
var selectable = new MacSelectableText("SHA-256: 9F86D081884C7D659A2FEAA0C55AD015");
```

---

## 7. 顶部胶囊轻提示：`MacToastManager`

`MacToastManager` 在窗口顶部居中悬浮展示 Liquid Glass 胶囊轻提示，支持 `Info` / `Success` / `Warning` / `Error` 语义徽章、最大并发条数（`MaxVisible`）、弹簧入场/退场动画、**鼠标悬停暂停倒计时**、点击关闭，以及**胶囊外区域命中测试透明穿透**（绝不阻塞下方按钮点击）。

> **提示**：请在渲染循环中定期调用 `toastManager.OnAnimationTick(deltaTime)`（挂入 `MacWindowRoot` 树中时由 `root.StepAnimations(dt)` 自动驱动），以推进弹簧入场与自动过期倒计时。

```csharp
using MacUI.Sharp.Controls;

var toastManager = new MacToastManager
{
    MaxVisible = 4,
    TopOffset = 16f,
    Spacing = 8f
};

toastManager.ToastDismissed += item =>
    Console.WriteLine($"Toast 已关闭: {item.Message}");

// 快捷方法与完整 Show 方法
MacToastItem saved = toastManager.Success("工作区配置已保存", durationSeconds: 3.0);
toastManager.Warning("磁盘剩余空间不足 10%", durationSeconds: 4.5);
toastManager.Error("网络连接已断开", durationSeconds: 5.0);
toastManager.Show("后台索引进行中…", MacAlertSeverity.Info, durationSeconds: 3.0);

// 手动提前关闭某条或清空全部
toastManager.Dismiss(saved.Id);
toastManager.Clear();
```

---

## 8. 右上角通知中心：`MacNotificationCenter`

`MacNotificationCenter` 还原 macOS 屏幕右上角通知中心卡片堆栈，包含毛玻璃圆角卡片、38×38 应用图标 Squircle 徽章、应用名称与时间戳、粗体标题、两行正文、**悬停时出现在卡片左上角的原生圆角 `×` 关闭胶囊**，以及可选的交互操作按钮（点击后执行 `OnAction` 并自动滑出关闭）。

```csharp
using MacUI.Sharp.Controls;

var notifications = new MacNotificationCenter
{
    CardWidth = 340f,
    MaxVisible = 5,
    TopOffset = 14f,
    RightOffset = 14f
};

notifications.NotificationDismissed += item =>
    Console.WriteLine($"通知已移除: {item.Title}");

// 方式 A：使用快捷重载（带交互按钮）
notifications.Show(
    title: "编译成功",
    message: "MacUI.Sharp 已在 .NET 4.8 与 .NET 8/9/10/11 全部构建通过。",
    severity: MacAlertSeverity.Success,
    actionText: "查看日志",
    onAction: () => Console.WriteLine("打开构建输出面板"),
    durationSeconds: 5.0);

// 方式 B：构造完整 MacNotificationItem（自定义应用名、图标、时间戳与关闭回调）
var customItem = new MacNotificationItem(
    title: "发现新版本 2.0",
    message: "全新 Liquid Glass 抽屉与命令面板现已就绪。",
    severity: MacAlertSeverity.Info,
    appName: "软件更新",
    timestampText: "刚刚",
    actionText: "立即更新",
    onAction: () => Console.WriteLine("开始下载更新"),
    onDismiss: () => Console.WriteLine("单条通知关闭回调"),
    durationSeconds: 8.0)
{
    Icon = MacIconGlyph.Sparkles
};

notifications.Show(customItem);
```

---

## 9. 四边滑出抽屉：`MacDrawer`

`MacDrawer` 是支持窗口四条边缘（`MacDrawerPlacement.Right` / `Left` / `Top` / `Bottom`）的弹簧滑出毛玻璃面板，内置暗色背景遮罩（`ShowBackdrop`）、标题与副标题头栏、圆形关闭按钮、可滚动正文区域（`Content` 自动托管于内置 `MacScrollViewer`）以及固定底栏（`Footer`）。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;

var bodyPanel = new MacStackPanel(MacOrientation.Vertical, spacing: 12f)
    .AddRange(
        new MacLabel("外观点缀色"),
        new MacTextField("输入预设名称"),
        new MacSwitch(isOn: true));

var footerBar = new MacStackPanel(MacOrientation.Horizontal, spacing: 8f)
    .AddRange(
        new MacPushButton("重置", MacButtonVariant.Secondary),
        new MacPushButton("保存更改", MacButtonVariant.Primary));

var inspectorDrawer = new MacDrawer(
    title: "属性检查器",
    subtitle: "实时调整当前视图材质与布局参数",
    placement: MacDrawerPlacement.Right)
{
    DrawerSize = 360f,
    ShowBackdrop = true,
    CloseOnBackdropClick = true, // 点击暗色遮罩自动收起
    Content = bodyPanel,
    Footer = footerBar
};

inspectorDrawer.OpenChanged += isOpen =>
    Console.WriteLine(isOpen ? "抽屉已展开" : "抽屉已收起");

// 触发平滑弹簧滑入 / 滑出（按 Escape 键也可关闭）
inspectorDrawer.Open();
// inspectorDrawer.Close();
```

---

## 10. 聚光灯新手引导：`MacTourOverlay`

`MacTourOverlay` 提供面向桌面端的新手功能导览浮层：使用**四矩形拼接暗色遮罩**将目标控件区域（`MacTourStep.TargetBounds`）完整挖空保持原色清晰可见，在目标外围绘制带脉冲呼吸动画的苹果强调色 Squircle 光晕环，并在一旁自动计算最佳位置弹出步骤说明卡（支持 `Skip` / `Back` / `Next` / `Done` 按钮与 `Left` / `Right` / `Enter` / `Escape` 键盘控制）。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var tourOverlay = new MacTourOverlay
{
    SpotlightPadding = 6f,
    SpotlightCornerRadius = 10f,
    PopoverWidth = 310f
};

tourOverlay.StepChanged += idx => Console.WriteLine($"进入引导第 {idx + 1} 步");
tourOverlay.Completed += () => Console.WriteLine("新手引导已完成！");
tourOverlay.Skipped += () => Console.WriteLine("用户跳过了新手引导");

var steps = new[]
{
    new MacTourStep(
        Title: "侧边栏工作区",
        Description: "在此快速切换项目目录、收藏夹与智能过滤器。",
        TargetBounds: sidebar.Bounds,
        Placement: MacPopupPlacement.RightStart),
    new MacTourStep(
        Title: "⌘K 快速命令面板",
        Description: "随时按下 ⌘K 或 Ctrl+K 模糊搜索并执行任意功能命令。",
        TargetBounds: searchButton.Bounds,
        Placement: MacPopupPlacement.BottomCenter),
    new MacTourStep(
        Title: "发布与导出",
        Description: "一键构建并导出跨平台原生应用包。",
        TargetBounds: publishButton.Bounds,
        Placement: MacPopupPlacement.BottomEnd)
};

// 启动导览（之后可通过 Next() / Previous() / Finish() / Skip() 程序化控制）
tourOverlay.Start(steps);
```
