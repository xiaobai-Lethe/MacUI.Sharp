# 主题系统、Liquid Glass 材质与排版指南

MacUI.Sharp（**V0.8-RC4**）内置了一套遵循 Apple Human Interface Guidelines (HIG) 的视觉、样式与动画系统，支持 **浅色 / 深色模式**、**Classic（macOS Sequoia 经典磨砂）与 Liquid Glass（macOS 26 液态玻璃）两种视觉风格**、**8 种系统强调色与任意自定义品牌色（OKLCH 感知配色 + WCAG-AA 对比度保证）**，并配套 **全局字体与字号缩放 / Token 覆写**、**零反射类名样式表（`MacStyle` / `MacStyleSheet`）**、**组合不透明度 `SaveLayer` 离屏合成** 与 **声明式关键帧/并行/顺序故事板动画（`MacStoryboard`）**。

此外，视觉与排版体系还涵盖 **SkSL 光学边缘折射高光**、**LCD 亚像素几何自适应与动态 DPI 缓存同步**，以及 **倾斜/装饰线、OpenType 排版特性、Unicode 双向文字（UAX #9）、自定义 `.ttf`/`.otf` 字体注册与内联富文本控件 `MacRichTextBlock`**，全部特性在 Windows 与 Linux（X11 / 原生 Wayland）及 `.NET Framework 4.8`、`net8.0`–`net11.0` 上表现一致。

---

## 1. 快速切换外观模式、视觉风格与强调色

`MacTheme` 是不可变对象，可以通过预设方法、工厂方法 `MacTheme.Create(...)` 或 `WithMode` / `WithStyle` / `WithAccent` 链式生成新主题，并应用到整个窗口或单个子树；如果应用包含多个窗口，也可以直接通过全局配置中心 `MacConfig` 一键同步所有已挂载窗口：

```csharp
using MacUI.Sharp.Facades;
using MacUI.Sharp.Theme;

// 1. 使用内置默认主题
MacTheme light = MacTheme.Light();
MacTheme dark = MacTheme.Dark();

// 2. 一次性组合创建：深色 + Liquid Glass + 紫色强调色
MacTheme liquidPurple = MacTheme.Create(
    mode: MacThemeMode.Dark,
    style: MacVisualStyle.LiquidGlass,
    accent: MacAccentColor.Purple);

// 3. 链式无副作用切换（适合绑定到顶部工具栏或设置面板）
MacTheme updated = windowRoot.Theme
    .WithMode(MacThemeMode.Dark)
    .WithStyle(MacVisualStyle.LiquidGlass)
    .WithAccent(MacAccentColor.Orange);

windowRoot.Theme = updated;

// 4. 通过全局 MacConfig 同步全部已挂载窗口（自动联动深色标题栏与主题过渡）
MacConfig.SetTheme(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue);
```

### 局部主题覆写（Nested Theme Scope）

每个 `MacElement` 都拥有 `LocalTheme`（可为 `null`，亦可通过 `.WithTheme(...)` 链式配置）与 `EffectiveTheme`（自动沿父链继承）。你可以为页面中的某个预览卡片或深色工具面板单独指定主题，而不影响整个窗口：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var darkPreviewCard = new MacCard
{
    LocalTheme = MacTheme.Create(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue),
    Padding = new MacThickness(20)
};
```

---

## 2. Classic（Sequoia）vs Liquid Glass（macOS 26）对比

| 视觉维度 | Classic（macOS Sequoia） | Liquid Glass（macOS 26 Tahoe） |
| :--- | :--- | :--- |
| 窗口圆角（`WindowCornerRadius`） | `12pt` 超椭圆 | `18pt` 大曲率超椭圆 |
| 卡片圆角（`CardCornerRadius`） | `10pt` | `16pt` |
| 控件圆角（`ControlCornerRadius`） | `6pt` | `10pt` |
| 表面材质与景深 | 细微渐变表面 + 克制外阴影 + 1px 柔和分隔线 | 高斯背景模糊（`DrawBackdropBlur`）+ 顶部高光镜面边（`TopSpecularHighlight`）+ HiDPI 蚀刻微噪点 + SkSL 光学边缘折射 |
| 侧边栏与工具栏 | 经典半透明 Vibrancy 磨砂材质 | 悬浮玻璃面板，带有内斜面高光与轻微棱镜色散层次感 |
| 适用场景 | 高密度工具软件、企业办公应用 | 创意工具、仪表盘或偏好现代透明质感的应用 |

```mermaid
flowchart LR
    Theme["MacTheme"] --> Mode["外观模式<br/>Light / Dark"]
    Theme --> Style["视觉风格<br/>Classic / LiquidGlass"]
    Theme --> Accent["强调色<br/>8 种系统色 / CreateCustom / CreateFromHex"]
    Theme --> Overrides["自定义覆写<br/>WithFontFamily / WithFontScale / WithOverrides"]
    Accent --> Oklch["OKLCH 配色计算<br/>OklchColorMath"]
    Oklch --> Hover["悬停 / 按压态色阶<br/>DeriveAccentShades"]
    Oklch --> Select["柔和选中高亮<br/>DeriveSelectionHighlight"]
    Oklch --> Focus["3pt 焦点环 & WCAG-AA 前景<br/>DeriveFocusRing / AccentForegroundColor"]
```

---

## 3. Liquid Glass 光学边缘折射与自动降级

Liquid Glass 之所以像一块有厚度的曲面玻璃，关键不只是背景模糊，还在于玻璃切角边缘的光学折射与受光层次。从 Series 0.6 起，`SkiaMacCanvas.DrawBackdropBlur` 集成了一套基于 SkSL（`SKRuntimeEffect`）的光学边缘折射着色器 **`SkiaLiquidGlassShader`**：

- **仅作用于薄斜面边缘**：在超椭圆圆角轮廓内侧约 `2.5–5.8 DIP` 的窄斜面带内，根据有向距离场（SDF）解析法线计算 **左上主镜面高光**、**右下内部反射补光**（轻微混入边框强调色），并在掠射圆角处叠加极克制的红/蓝通道棱镜色散。
- **正文区域零干扰**：着色器输出严格预乘 Alpha，在斜面带内侧平滑衰减至 `0`，大尺寸玻璃面板还会直接按外圈描边方式仅对边缘像素执行 SkSL 求值，既降低片元开销，也确保玻璃上方文字的锐度与对比度完全不受影响。

### 3.1 运行时开关与强度调节

通过 `MacConfig` 可以随时开关或微调折射强度，修改后会自动触发所有已挂载窗口重绘：

| 配置项 | 类型 | 默认值 | 说明 |
| :--- | :---: | :---: | :--- |
| `MacConfig.LiquidGlassRefractionEnabled` | `bool` | `true` | 全局开启或关闭 Liquid Glass 光学边缘折射高光 |
| `MacConfig.LiquidGlassRefractionStrength` | `float` | `0.35f` | 光学折射强度，自动钳制到 `[0.0 .. 1.0]`；传入 `NaN` 或无穷大会被安全忽略，设为 `0` 等效关闭 |

```csharp
using MacUI.Sharp.Facades;
using MacUI.Sharp.Skia;

// 1. 适当增强液态玻璃的边缘折射质感（例如在视觉展示页或大卡片工作区）
MacConfig.LiquidGlassRefractionEnabled = true;
MacConfig.LiquidGlassRefractionStrength = 0.55f;

// 2. 如偏好更克制的扁平磨砂观感，可随时关闭边缘折射
MacConfig.LiquidGlassRefractionEnabled = false;

// 3. 查询当前运行环境是否支持 SkSL 运行时着色器（便于诊断日志）
if (!SkiaLiquidGlassShader.IsAvailable)
{
    Console.WriteLine($"SkSL 折射着色器已自动降级：{SkiaLiquidGlassShader.CompileError}");
}

// 4. 调用 MacConfig.ResetDefaults() 会恢复默认开启与 0.35f 强度
```

### 3.2 `PowerSaver` 与软件渲染自动降级

应用无需针对不同显卡或电池模式手写分支逻辑，渲染API 会根据当前性能模式与后端状态自动择优降级：

| 运行场景 | 背景模糊与微噪点 | 光学边缘折射（`SkiaLiquidGlassShader`） | 视觉与性能平衡 |
| :--- | :--- | :--- | :--- |
| **GPU + `HighQuality`** | `1.0x` 全分辨率高斯模糊 + HiDPI 微噪点 | 完整启用（按 `LiquidGlassRefractionStrength` 渲染） | 最高光学还原度，适合独显工作站与设计展示 |
| **GPU + `Balanced`（默认）** | `0.5x` 半分辨率缓存模糊 + HiDPI 微噪点 | 完整启用（仅对大面板边缘斜面带求值） | 兼顾液态玻璃质感与高刷流畅度 |
| **CPU 软件渲染 + `Balanced`** | 自动跳过高开销多遍 CPU 高斯卷积，切换为增强色调 + 顶部玻璃光泽渐变 + HiDPI 微噪点 | 若 SkSL 可用则保留轻量化边缘折射，不可用时无缝跳过 | 避免无 GPU 环境下帧率骤降，同时保持层次通透 |
| **任意后端 + `PowerSaver`** | 跳过高斯模糊与微噪点，自动提升半透明色调覆盖率（`BoostPowerSaverTint`） | **自动跳过**，不执行 SkSL 折射着色 | 核显笔记本电池模式、远程桌面下最低功耗 |
| **底层不支持 SkSL 的受限环境** | 保持当前模式的模糊、光泽与镜面边框 | 首次惰性编译失败后将 `IsAvailable` 置为 `false`，静默降级为无操作 | 永不抛出异常，界面始终正常渲染 |

::: tip 性能模式联动说明
三档性能模式（`HighQuality` / `Balanced` / `PowerSaver`）与帧率解锁策略的完整配置可参阅 [性能模式、帧率解锁与渲染优化](./performance-and-frame-rate.md)。
:::

---

## 4. 8 种系统强调色（`MacAccentColor`）

MacUI.Sharp 内置全部 8 种 macOS 系统强调色，并在浅色和深色模式下分别校准了色值，避免高饱和颜色在深色背景下显得刺眼：

| 枚举值 | 苹果名称 | 视觉气质 | 典型用途 |
| :--- | :--- | :--- | :--- |
| `MacAccentColor.Blue` | 蓝色（默认） | 清澈、专业、通用 | 默认系统强调色、主按钮、选区 |
| `MacAccentColor.Purple` | 紫色 | 创意、优雅 | 设计工具、创作类工作区 |
| `MacAccentColor.Pink` | 粉色 | 活泼、现代 | 媒体应用、音乐与个人工具 |
| `MacAccentColor.Red` | 红色 | 醒目、强调 | 高关注状态、红韵主题 |
| `MacAccentColor.Orange` | 橙色 | 温暖、活力 | 生产效率、日历与提醒类应用 |
| `MacAccentColor.Yellow` | 黄色 | 明亮、轻量 | 笔记、高亮标注型界面 |
| `MacAccentColor.Green` | 绿色 | 自然、稳健 | 通讯、健康与系统监控仪表盘 |
| `MacAccentColor.Graphite` | 石墨灰 | 极简、无干扰 | 照片/视频后期、色彩敏感的专业修图软件 |

---

## 5. OKLCH 配色计算（`OklchColorMath`）

直接用 RGB 或 HSL 调整亮度往往会出现明暗不均（同样 50% 亮度的黄色看起来比蓝色亮得多，低饱和灰色和高饱和红粉色用相同比例提亮后对比度差异也很大）。MacUI.Sharp 在 `MacUI.Sharp.Design` 中实现了 **sRGB ↔ Linear RGB ↔ LMS ↔ OKLab ↔ OKLCH** 转换，并通过 `MathHelper.Cbrt` 保证 `.NET Framework 4.8` 与 `.NET 8–11` 的计算结果一致。

### 5.1 色彩转换与感知微调

```csharp
using MacUI.Sharp.Design;
using MacUI.Sharp.Primitives;

// sRGB -> OKLCH -> 感知调整 -> sRGB
MacColor appleBlue = MacColor.FromHex("#007AFF");
OklchColor oklch = OklchColorMath.RgbToOklch(appleBlue);

// 保持感知色相与色度自然的前提下提亮 6%
MacColor lighter = OklchColorMath.Adjust(appleBlue, lightnessDelta: 0.06, chromaDelta: -0.01);

// 精确派生 Light1 / Dark1 / Dark2 三档感知色阶
(MacColor light1, MacColor dark1, MacColor dark2) = OklchColorMath.DeriveAccentShades(appleBlue);
```

### 5.2 选中高亮防过曝（ChromaCap 机制）

`OklchColorMath.DeriveSelectionHighlight(MacColor accent, bool isDark)` 会根据当前明暗模式计算柔和的列表/文本选中底色，并通过 **ChromaCap（色度上限钳制）** 解决经典配色难题：

- 当用户选择高饱和的 **Red / Pink / Orange** 时，ChromaCap 会将选中高亮背景的色度限制在柔和可读区间，防止文字前景可读性下降；
- 当用户选择低饱和的 **Graphite（石墨灰）** 时，原有极低色度不会被错误拉伸，依然保持纯粹的中性灰质感。

### 5.3 苹果焦点环色派生

`OklchColorMath.DeriveFocusRing(MacColor accent, bool isDark)` 自动从当前强调色生成柔和半透明的 3pt 外围焦点环色彩（即 `MacTheme.FocusRingColor`），所有输入控件在获得键盘焦点时均使用该令牌，确保跨主题的一致观感。

---

## 6. 动态语义色、Apple HIG 排版字号与控件尺寸

### 6.1 `MacDynamicColor`

对于需要在浅色/深色间自动切换的业务自定义色，可以使用 `MacDynamicColor`：

```csharp
using MacUI.Sharp.Design;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var statusBadgeBg = new MacDynamicColor(
    Light: MacColor.FromHex("#E8F5E9"),
    Dark: MacColor.FromHex("#1B3B24"));

MacColor resolved = statusBadgeBg.Resolve(theme.IsDark);
MacColor resolvedByMode = statusBadgeBg.Resolve(MacThemeMode.Dark);
```

### 6.2 Apple HIG 11 级排版字号（`MacTypographyRole`）

MacUI.Sharp 内置了 Apple HIG 的 11 级字号与行高规范，可直接通过 `MacTypography` 或 `theme.Typography` 获取对应的 `MacTextStyle`：

| 排版角色 (`MacTypographyRole`) | 标准字号 (pt) | 行高 (pt) | 字重 | 使用场景 |
| :--- | :---: | :---: | :--- | :--- |
| `LargeTitle` | 26 | 32 | Regular | 页面主大标题、欢迎页标题 |
| `Title1` | 22 | 26 | Regular | 顶级分区主标题 |
| `Title2` | 17 | 22 | Regular | 次级模块标题、弹窗主标题 |
| `Title3` | 15 | 20 | Regular | 卡片标题、侧边栏大组标题 |
| `Headline` | 13 | 16 | Bold | 强调小标题、表单组名 |
| `Body` | 13 | 16 | Regular | 通用正文、控件标准文本 |
| `Callout` | 12 | 15 | Regular | 说明性呼出文案、次要提示 |
| `Subheadline` | 11 | 14 | Regular | 副标题、列表辅助信息 |
| `Footnote` | 10 | 13 | Regular | 页脚说明、表单校验提示 |
| `Caption1` | 10 | 13 | Regular | 图注、徽章、时间戳 |
| `Caption2` | 10 | 13 | Medium | 极小辅助标签、次要状态 |

### 6.3 4 档控件尺寸规范（`ControlSize`）

通过 `ControlSizeMetrics` 获取不同紧凑度下的标准高度、字号与圆角（Classic / LiquidGlass）：

| 尺寸档位 (`ControlSize`) | 标准高度 (pt) | 字号 (pt) | Classic / LiquidGlass 圆角 | 适用界面密度 |
| :--- | :---: | :---: | :---: | :--- |
| `Mini` | 16 | 10 | `3.5pt` / `5pt` | 极高密度检查器（Inspector）、悬浮微工具面板 |
| `Small` | 20 | 11 | `4.5pt` / `7pt` | 工具栏次要控件、紧凑表格行内按钮 |
| `Regular` | 24 | 13 | `6pt` / `10pt` | macOS 默认桌面交互标准（绝大多数表单与对话窗） |
| `Large` | 32 | 14 | `8pt` / `12pt` | 突出主操作按钮、引导页与触控友好区域 |

---

## 7. 富文本排版、双向文字（BiDi）、OpenType 与自定义字体

Series 0.6 将文本排版从“纯单色单样式字符串”升级为完整的国际化专业排版体系。这些属性直接定义在不可变记录 **`MacTextStyle`** 上，并同步暴露给 `MacLabel`、`MacSelectableText`、`MacSearchHighlightText` 以及全新的多样式富文本控件 **`MacRichTextBlock`**。

### 7.1 字体倾斜（`MacFontSlant`）、装饰线（`MacTextDecorations`）与 `OpenTypeFeatures`

| 能力 | 类型 / 属性 | 可选值与常见写法 | 底层行为亮点 |
| :--- | :--- | :--- | :--- |
| **字体倾斜** | `MacFontSlant`（`Slant` / `FontSlant`） | `Upright`、`Italic`、`Oblique` | 优先通过 `SkiaTypefaceCache` 匹配真实斜体字形；当目标字体（如部分中文字体）不含真斜体时，自动施加平滑合成倾斜（`SkewX = -0.22f`），不会回退成直立字 |
| **文本装饰线** | `MacTextDecorations`（`[Flags]`）与 `DecorationColor` | `None`、`Underline`、`Strikethrough`、`Overline`（可按位组合，如 `Underline \| Strikethrough`） | 读取字体自身 `UnderlinePosition` / `StrikeoutPosition` 度量并自动做物理像素网格对齐；`DecorationColor` 为 `null` 时默认跟随文字前景色 |
| **OpenType 特性** | `string? OpenTypeFeatures` | 逗号、分号或空格分隔，例如 `"tnum,liga,zero"`、`"-kern,+smcp"`、`"ss01=2"`，也兼容 CSS 风格 `"'tnum' 1, 'kern' 0"` | 由 `SkiaHarfBuzzTextShaper` 通过无正则、NativeAOT 安全的解析器交给 HarfBuzz 执行 GSUB/GPOS 塑形，非法标签静默忽略不抛异常 |

桌面界面中几个非常实用的 OpenType 标签：

- **`tnum`（等宽数字 / Tabular Figures）**：让计时器、FPS 仪表盘、财务金额与表格数字列保持对齐，数值每秒刷新时彻底告别左右抖动；
- **`zero`（斜杠零）**：在序列号、密钥、代码片段中清晰区分 `0` 与 `O`；
- **`liga` / `calt` 与 `-liga`**：按需开启连字与上下文替代（如代码字体箭头 `=>`、`!=`），或在需要逐字精确展示的字段中关闭连字；
- **`smcp`（小型大写字母）**：适合精致的仪表盘分组标签或出版物风格副标题。

在 `MacLabel` 上可以直接使用属性或链式扩展方法（`MacUI.Sharp.Core`）：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. 仪表盘数字：启用等宽数字 (tnum) + 斜杠零 (zero)，刷新时不抖动
var metricLabel = new MacLabel("01:24:08.50", MacTypographyRole.Title2)
    .WithOpenTypeFeatures("tnum,zero");

// 2. 斜体 + 下划线/删除线组合（可单独指定装饰线颜色）
var priceLabel = new MacLabel("¥299.00", MacTypographyRole.Callout)
    .WithSlant(MacFontSlant.Italic)
    .WithDecorations(
        MacTextDecorations.Strikethrough | MacTextDecorations.Underline,
        decorationColor: MacColor.FromHex("#FF3B30"));

// 3. 在自定义控件中直接构造 MacTextStyle
var customStyle = new MacTextStyle("SF Pro Text", 14f, MacFontWeight.Medium)
{
    Slant = MacFontSlant.Oblique,
    Decorations = MacTextDecorations.Overline,
    OpenTypeFeatures = "tnum,+smcp",
    FlowDirection = MacFlowDirection.Auto
};
```

### 7.2 Unicode 双向文字（UAX #9）与 `MacFlowDirection`

针对阿拉伯语、希伯来语等从右向左（RTL）语言，以及“中文 / 英文 + 阿拉伯语 + 阿拉伯数字”混排场景，框架内置了零外部依赖、完全兼容 NativeAOT 的 Unicode 双向算法引擎 **`MacUnicodeBiDi`**（`MacUI.Sharp.Text`）：

- **`MacFlowDirection.Auto`（默认）**：按 UAX #9 规则 P2–P3 根据段落中首个强方向字符自动判定基方向（纯 LTR 文本走 `O(N)` 零分配快路径，零额外开销）；
- **`MacFlowDirection.LeftToRight` / `MacFlowDirection.RightToLeft`**：显式锁定段落阅读方向；
- **智能对齐与数字保序**：`MacTextAlignment.Start` 与 `End` 会随段落基方向逻辑切换（RTL 段落的 `Start` 自动靠右对齐），且嵌入在阿拉伯语段落中的西方数字（如 `"مرحبا 123"`）会按 UAX #9 保持 `"123"` 从左到右阅读，不会被错误反转成 `"321"`。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;

// 控件层直接指定或自动探测双向排版
var bidiLabel = new MacLabel("مرحبا 123 — MacUI.Sharp", MacTypographyRole.Body)
    .WithFlowDirection(MacFlowDirection.Auto);

// 如编写自定义文本控件，也可以直接调用 MacUnicodeBiDi 解析视觉分段
MacFlowDirection dir = MacUnicodeBiDi.DetectParagraphDirection("مرحبا 123"); // RightToLeft
IReadOnlyList<MacBiDiRun> visualRuns = MacUnicodeBiDi.ResolveVisualRuns("Hello مرحبا 123");
foreach (MacBiDiRun run in visualRuns)
{
    string slice = "Hello مرحبا 123".Substring(run.StartIndex, run.Length);
    Console.WriteLine($"Visual#{run.VisualOrderIndex}: \"{slice}\" (Level={run.Level}, RTL={run.IsRightToLeft})");
}
```

### 7.3 自定义与内嵌字体注册（`MacFontRegistry`）

跨平台桌面应用常需要自带品牌字体、等宽代码字体或专业符号字体，而不能指望用户的 Windows 或 Linux 机器预先安装它们。**`MacFontRegistry`**（`MacUI.Sharp.Text`）提供了线程安全、NativeAOT 友好的进程级字体注册表，支持 `.ttf`、`.otf`、`.ttc`、`.woff` 及可变字体：

- **解析优先级最高**：`SkiaTypefaceCache` 会先在 `MacFontRegistry` 中查找已注册字体，未命中时再回退至操作系统字体管理器；
- **灵活的别名与样式覆盖**：注册时可指定 `aliasFamily`（统一跨平台字体家族名）、`weightOverride` 与 `slantOverride`，避免某些字体文件内部元数据不规范导致匹配偏差；
- **热更新通知**：注册或注销字体时会自动递增 `MacFontRegistry.Revision` 并触发 `FontsChanged` 事件，`SkiaTypefaceCache` 与 `MacRichTextBlock` 会自动同步最新字体。

```csharp
using System.Reflection;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;

// 1. 从本地文件注册自定义字体并指定统一家族别名
MacRegisteredFont brandRegular = MacFontRegistry.RegisterFontFromFile(
    filePath: "Assets/Fonts/Inter-Regular.ttf",
    aliasFamily: "AppBrandSans",
    weightOverride: MacFontWeight.Regular,
    slantOverride: MacFontSlant.Upright);

// 2. 从嵌入程序集资源（EmbeddedResource）的 Stream 注册斜体或代码字体（适合单文件 / NativeAOT 分发）
using (Stream? stream = Assembly.GetExecutingAssembly()
    .GetManifestResourceStream("MyApp.Fonts.JetBrainsMono-Italic.otf"))
{
    if (stream is not null)
    {
        MacFontRegistry.RegisterFont(
            stream,
            aliasFamily: "AppCodeMono",
            weightOverride: MacFontWeight.Regular,
            slantOverride: MacFontSlant.Italic);
    }
}

// 3. 之后在任意 MacTextStyle / MacRichTextBlock 中直接使用注册别名即可
var style = new MacTextStyle("AppBrandSans", 14f, MacFontWeight.Regular);

// 4. 按需注销单个字体或清空全部自定义字体
MacFontRegistry.UnregisterFont(brandRegular.Id);
```

### 7.4 多样式内联富文本控件（`MacRichTextBlock`）

当同一段落里需要混排 **粗体、斜体、彩色强调、行内代码圆角胶囊、上下标（`BaselineOffset`）、删除线与可点击超链接** 时，无需再用多个 `MacLabel` 手动拼接——直接使用 **`MacRichTextBlock`**（`MacUI.Sharp.Controls`）配合 **`MacFormattedText`**（`MacUI.Sharp.Text`）即可：

- **声明式分段构建**：`MacFormattedText` 提供 `Append`、`AppendBold`、`AppendItalic`、`AppendUnderline`、`AppendStrikethrough`、`AppendCode`、`AppendLink` 等链式方法，每个 `MacTextSpan` 都支持独立覆盖字体、字号、字重、倾斜、前景色、圆角胶囊背景色、装饰线、基线偏移（上标正值 / 下标负值）与自定义 `Tag`；
- **开箱即用的桌面交互**：内置自动换行（`WordWrap`）、基线对齐、双向排版（`FlowDirection`）、鼠标拖选 / 双击选词 / 三击全选、`Ctrl/Cmd+A` 全选与 `Ctrl/Cmd+C` 剪贴板复制（可通过 `IsSelectable = false` 关闭）；
- **精准链接点击保护**：带有非空 `Tag` 的分段会自动呈现悬停高亮与手形光标，并内置 `3 DIP` 拖拽死区——用户拖选跨越链接的文字时不会误触发 `LinkClicked` 事件。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Text;

var doc = new MacFormattedText()
    .Append("MacUI.Sharp ")
    .AppendBold("V0.8-RC4")
    .Append(" 现已支持 ")
    .AppendItalic("真斜体与合成斜体")
    .Append("、")
    .AppendCode("OpenType", background: MacColor.FromRgba(120, 128, 145, 0.18))
    .Append(" 特性、上标 ")
    .Append("2", fontSize: 10f, baselineOffset: 4f)
    .Append(" 与 ")
    .AppendStrikethrough("旧版手动拼接")
    .Append("，详情请查看 ")
    .AppendLink("排版文档", "https://xiaobai-lethe.github.io/MacUI.Sharp/");

var richText = new MacRichTextBlock(doc)
{
    WordWrap = true,
    LineSpacing = 5f,
    IsSelectable = true,
    FlowDirection = MacFlowDirection.Auto,
    TextAlignment = MacTextAlignment.Start
};

richText.LinkClicked += tag =>
{
    Console.WriteLine($"用户点击了内联链接：{tag}");
};

richText.SelectionChanged += selected =>
{
    if (!string.IsNullOrEmpty(selected))
        Console.WriteLine($"当前选中文本：{selected}");
};

// 如果后续在原实例上直接调用 doc.Append(...) 修改分段，请通知控件刷新排版缓存：
// doc.Append("（已更新）");
// richText.InvalidateTextLayout();
```

---

## 8. 亚像素几何（Subpixel Geometry）与动态 DPI 缓存同步

高分屏与多显示器混合缩放（例如主屏 200% 4K + 副屏 100% 1080p，或特殊 BGR/竖屏面板）是桌面端字体发虚、彩边和缓存模糊的常见诱因。Series 0.6 在配置层与 Skia 渲染API 中打通了完整的自动适配链路。

### 8.1 LCD 亚像素排列与防彩边保护（`MacSubpixelGeometry`）

通过 **`MacConfig.PreferredSubpixelGeometry`** 可以控制不透明表面上的 LCD 亚像素抗锯齿像素排列，并与 **`MacConfig.TextRenderingMode`**（`Auto` / `ClearTypeGridFit` / `AntiAliasGridFit` / `SmoothAntiAlias`）配合使用：

| `MacSubpixelGeometry` 枚举值 | 含义与适用显示器 |
| :--- | :--- |
| `Auto`（默认） | 自动调用平台探测器 `SkiaSurfaceHost.PlatformPixelGeometryDetector` 读取系统面板设置，探测失败时回退为 `RgbHorizontal` |
| `RgbHorizontal` | 标准横向 RGB 条纹 LCD 面板（绝大多数桌面显示器） |
| `BgrHorizontal` | 横向 BGR 条纹面板（常见于部分 4K VA 面板、电视或倒置挂载显示器） |
| `RgbVertical` | 竖向 RGB 条纹面板（90° 旋转竖屏） |
| `BgrVertical` | 竖向 BGR 条纹面板（270° 旋转竖屏） |
| `Unknown` | 强制关闭 LCD 亚像素彩边渲染，统一使用灰度抗锯齿（适合 OLED 特殊像素排列或需要截图无彩边输出时） |

**跨平台自动探测与透明背景防彩边机制：**

- **Windows（Win32）**：在 `Auto` 模式下通过 `SystemParametersInfoW` 自动查询系统是否开启平滑与 ClearType，以及 ClearType 子像素方向（RGB / BGR）；未启用 ClearType 时自动退回 `Unknown`（灰度抗锯齿）。
- **Linux（X11）**：在 `Auto` 模式下自动读取 `RESOURCE_MANAGER` 中的 `Xft.rgba` 配置（支持 `rgb`、`bgr`、`vrgb`、`vbgr`、`none`）。
- **透明窗口强制防彩边**：一旦窗口启用了逐像素透明（`SkiaSurfaceHost.RequiresPerPixelAlpha == true`，例如 Windows Mica / Acrylic / Tabbed 背景材质或透明 ARGB 浮窗），`SkiaSurfaceHost.ResolveEffectivePixelGeometry(true)` 会**强制返回 `SKPixelGeometry.Unknown`**（忽略手动覆盖），彻底杜绝半透明背景上出现红蓝文字彩边。

```csharp
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;

// 1. 绝大多数场景保持默认 Auto 即可自动匹配系统 ClearType / Xft.rgba
MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.Auto;

// 2. 针对特定 BGR 显示器或 OLED 屏幕手动指定亚像素模式（立即刷新所有已挂载窗口）
MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.BgrHorizontal;
// OLED 或需要纯灰度柔和字形时：
MacConfig.PreferredSubpixelGeometry = MacSubpixelGeometry.Unknown;
MacConfig.TextRenderingMode = MacTextRenderingMode.SmoothAntiAlias;
```

### 8.2 动态 DPI 变更广播与 Skia 缓存自动同步（`MacConfig.DpiScaleChanged`）

当用户把窗口从 `100%` 缩放显示器拖到 `150%` 或 `200%` 高分屏，或在系统设置里实时修改缩放比例时：

1. **平台事件触发**：Windows 收到 `WM_DPICHANGED`、Linux X11 检测到 `RESOURCE_MANAGER` 中的 `Xft.dpi` 变更，或宿主调用 `SkiaSurfaceHost.NotifyDpiScaleChanged(newScale)` 时，会通过 `MacConfig.NotifyDpiScaleChanged(oldDpiScale, newDpiScale)` 在 UI 线程上广播 **`MacConfig.DpiScaleChanged`** 事件（自动过滤非有限值、`<= 0` 及 `< 0.01` 的微小抖动，并隔离单个订阅者异常，防止影响其他监听方）。
2. **Skia 缓存自动失效与重建**：`SkiaResourceCaches` 会自动订阅 `MacConfig.DpiScaleChanged`（`EnsureDpiListenerRegistered()`）。当缩放变化幅度 `>= 0.05` 时，`SkiaResourceCaches.OnDpiScaleChanged` 会安全清理与物理像素强相关的共享缓存——包括 **`SkiaShadowBitmapCache`**（阴影位图）、**`SkiaFontCache`**（字体与度量）、**`SkiaGradientShaderCache`**（渐变着色器）、**`SkiaTextMeasurer`**（排版与测量缓存），并修剪已退役的模糊滤镜缓存，同时递增 **`SkiaResourceCaches.DpiInvalidationCount`**。所有正在被渲染线程借用的原生资源受活跃租约（Active Lease）保护，绝不会在绘制中途被误释放。

如果业务代码中缓存了按物理像素烘焙的自定义图标或离屏位图，也可以直接订阅 `MacConfig.DpiScaleChanged` 保持同步：

```csharp
using MacUI.Sharp.Facades;
using MacUI.Sharp.Skia;

MacConfig.DpiScaleChanged += (oldScale, newScale) =>
{
    Console.WriteLine($"窗口 DPI 缩放已切换：{oldScale:0.##}x -> {newScale:0.##}x");
    // 在此清理业务侧按物理像素缓存的自定义位图或图标
    MyAppIconCache.Clear();
};

// 如需在诊断面板中观察自动缓存失效次数：
Console.WriteLine($"Skia DPI 缓存同步次数：{SkiaResourceCaches.DpiInvalidationCount}");
```

---

## 9. 多语言国际化切换（`MacLocalization`）与内置控件联动

`MacUI.Sharp.Localization` 内置了无外部依赖的多语言组件 **`MacLocalization`**，自带简体中文（`zh-CN`）与英文（`en-US`）词条，支持运行时直接切换以及追加自定义业务字典。

### 9.1 运行时热切换与自定义词典

```csharp
using MacUI.Sharp.Localization;

// 1. 查看或切换全局语言（自动规范化 "zh" -> "zh-CN"、"en" -> "en-US"）
MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;

// 2. 一键在中英文间热切换并响应 LanguageChanged 事件
MacLocalization.Current.LanguageChanged += nextLang =>
{
    Console.WriteLine($"应用语言已热切换为: {nextLang}");
    windowRoot.InvalidateMeasure();
    windowRoot.InvalidateVisual();
};
string activeLang = MacLocalization.Current.ToggleChineseEnglish();

// 3. 批量注册业务词典或新增语种（查找顺序：CurrentLanguage -> en-US -> fallback -> key）
MacLocalization.Current.RegisterDictionary("zh-CN", new Dictionary<string, string>
{
    ["app.brand"] = "苹果风格设计工作台",
    ["app.welcome"] = "欢迎回来，{0}"
});
MacLocalization.Current.SetTranslation("en-US", "app.brand", "macOS Design Studio");

// 4. 在业务控件中按 key、模板格式化或内联双语选取
string brand = MacLocalization.Current.Get("app.brand");
string welcome = MacLocalization.Current.Format("app.welcome", "Alex");
string quickLabel = MacLocalization.Current.Pick("应用更改", "Apply Changes");
```

### 9.2 内置核心控件自动国际化清单

当修改 `MacLocalization.Current.CurrentLanguage` 后，以下内置控件会自动读取对应语言的文案，无需逐个重写模板：

| 控件分类 | 自动联动控件 | 随语言变化的内置文案 |
| :--- | :--- | :--- |
| **日历与日期选择器** | `MacCalendar`, `MacDatePicker`, `MacDateRangePicker` | 1–12 月名、星期缩写（日–六 / Su–Sa）、年月标题（`2026年6月` / `June 2026`）、`今天 / Today`、`清除 / Clear`、区间天数汇总 |
| **文件对话框与上传** | `MacFileDialogView`, `MacFileUploadDragger` | 列标题（`名称 / 修改日期 / 大小 / 种类`）、侧栏分组（`个人收藏 / 位置`）、`新建文件夹`、`打开 / 保存 / 取消`、拖拽上传提示 |
| **表格、树与图表** | `MacDataGrid`, `MacTreeView`, `MacTreeDataGrid`, `MacTreeSelect`, `MacVirtualListView`, `MacChart` | `暂无数据 / No Data`、`总计 / Total`、搜索占位词、默认系列/扇区标签 |
| **弹窗、引导与专业控件** | `MacAlertDialog`, `MacTourOverlay`, `MacEmptyState`, `MacCodeEditor`, `MacPropertyGrid`, `MacKeyRecorder`, `MacCascader`, `MacColumnView`, `MacStatusBar`, `MacSearchField` | 默认确认/取消按钮、步骤进度（`第 1 / 4 步` / `1 / 4`）、`录制快捷键 / Record Shortcut`、`请选择... / Select...`、`正在处理... / Working...` |

更多多语言与专业控件用法请参阅 [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md#_2-多语言国际化引擎-maclocalization)。

---

## 10. 材质与几何渲染缓存（`SquirclePathCache` 与 `FrostedGrainShaderCache`）

界面单帧内通常会绘制几十上百个超椭圆（Squircle）圆角卡片、按钮与 Liquid Glass 磨砂面板。为避免每帧反复创建底层 Skia 对象与着色器，`MacUI.Sharp.Skia` 在 **`SkiaResourceCaches`** 中提供了线程安全的进程级资源缓存体系：

### 10.1 `SquirclePathCache`（超椭圆路径 LRU 缓存）

- **几何归一化与量化键值**：将任意矩形尺寸与四角圆角半径统一归一化到原点 `(0, 0, w, h)`，按 **`0.25 DIP`** 步进量化宽高与圆角（平滑度按 `0.01` 量化），显著提升同尺寸列表行、按钮与卡片的命中率；
- **有界 LRU 与租约保护**：全局共享实例 `SquirclePathCache.Shared` 默认上限 **`256` 项**（`DefaultMaxEntries`），超出后按 LRU 自动淘汰，并通过引用租约（Active Lease）确保并发线程正在借用路径时绝不会提前释放底层原生 `SKPath`；
- **零分配平移复用**：`SkiaMacCanvas` 调用 `CopyTranslatedTo` / `AddTranslatedTo` / `WithOriginPath` 直接将原点缓存路径平移到目标位置，消除每帧重复曲线求解与原生内存分配。

### 10.2 `FrostedGrainShaderCache`（HiDPI 预烘焙磨砂微噪点着色器）

- Liquid Glass 与 macOS Vibrancy 磨砂面板在背景高斯模糊之上叠加了一层极细微的蚀刻玻璃颗粒（`NoiseOpacity`）。
- `FrostedGrainShaderCache` 在首次使用时以确定性 Perlin 分形噪声（`BaseFrequencyX = 0.65f`、`BaseFrequencyY = 0.65f`、`NumOctaves = 1`、`Seed = 0f`）预烘焙一张无缝平铺的 **`128 × 128`** 纹理块，并按 **`0.25x`** 步进（`1.0x`–`4.0x`）做逆向缩放分桶缓存，让不同 DPI 屏幕都能渲染出清晰细腻的 1 物理像素蚀刻颗粒，同时保证相邻帧之间噪点稳定不闪烁。

```csharp
using MacUI.Sharp.Skia;

// 1. 读取全局 Squircle 路径缓存命中统计（便于性能分析）
SquirclePathCache cache = SkiaResourceCaches.SharedSquircleCache;
Console.WriteLine($"Squircle Cache: {cache.EntryCount}/{cache.MaxEntries}, Hits={cache.CacheHits}, Misses={cache.CacheMisses}");

// 2. 获取适配当前 DPI 缩放的进程级共享磨砂微噪点着色器（注意：切勿手动 Dispose 共享实例）
var sharedGrainShader = SkiaResourceCaches.GetFrostedGrainShader(dpiScale: 2.0f);

// 3. 在页面大幅切换或内存吃紧时，可主动回收已退役对象或清空可淘汰缓存
SkiaResourceCaches.TrimAll();
```

---

## 11. 自定义品牌色主题、字体缩放与 Token 覆写

除 8 种 macOS 系统强调色外，`MacTheme` 支持以任意品牌色作为种子生成完整的不可变自定义主题，并在 OKLCH 感知色彩空间中自动派生整套交互态色阶与 **WCAG-AA（>= 4.5:1）** 前景文字色，同时保持所有原生 `With*` 链式操作无副作用：

| 工厂 / 派生方法 | 作用说明 |
| :--- | :--- |
| `MacTheme.CreateCustom(mode, style, customBrandAccent, fontFamily, fontScale, overrides)` | 从任意 `MacColor` 品牌种子创建主题，可选自定义字体、字号倍率与 `MacThemeOverrides` |
| `MacTheme.CreateFromHex(mode, style, accentHex, fontFamily, fontScale)` | 直接从十六进制品牌色（如 `"#00C2A8"`、`"#F5B700"`）快速创建主题 |
| `theme.WithAccentColor(MacColor)` | 替换品牌强调色并重新派生 `AccentHover` / `AccentPressed` / `AccentTint` / `AccentSelection` / `FocusRingColor` / `LinkColor` 与 WCAG-AA `AccentForegroundColor` |
| `theme.WithFontFamily(fontFamily, monospaceFontFamily)` | 统一指定常规 UI 字体与等宽代码字体（同步作用于全部 11 级 `Typography` 角色） |
| `theme.WithFontScale(float)` | 全局字号缩放倍率，安全钳制至 `[0.5, 3.0]`，适合高分屏辅助阅读或紧凑专业面板 |
| `theme.WithOverrides(MacThemeOverrides)` | 局部覆写 `WindowBackground`、`SurfaceBackground`、`CardBackground`、`PrimaryText`、`SecondaryText`、`BorderColor`、`CornerRadiusScale`（`[0.0, 3.0]`）以及业务自定义 `CustomTokens` |

```csharp
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

// 1. 直接由十六进制品牌色构建 OKLCH 主题（亮黄自动选深色前景，深蓝自动选白色前景，严格满足 >= 4.5:1 对比度）
MacTheme tealGlass = MacTheme.CreateFromHex(
    mode: MacThemeMode.Dark,
    style: MacVisualStyle.LiquidGlass,
    accentHex: "#00C2A8",
    fontFamily: "Inter",
    fontScale: 1.1f);

double contrast = MacTheme.ComputeContrastRatio(tealGlass.AccentForegroundColor, tealGlass.AccentColor);
Console.WriteLine($"品牌按钮对比度: {contrast:0.00}:1（HasCustomAccent={tealGlass.HasCustomAccent}）");

// 2. 在已有主题上链式叠加字体、缩放倍率与设计令牌覆写（原 baseTheme 保持不可变）
MacTheme baseTheme = MacTheme.Light(MacVisualStyle.Classic, MacAccentColor.Blue);
MacTheme enterpriseTheme = baseTheme
    .WithAccentColor(MacColor.FromHex("#0F766E"))
    .WithFontFamily("Inter", monospaceFontFamily: "JetBrains Mono")
    .WithFontScale(1.15f)
    .WithOverrides(new MacThemeOverrides
    {
        WindowBackground = MacColor.FromHex("#FAFBFD"),
        BorderColor = MacColor.FromHex("#D0D7DE"),
        CornerRadiusScale = 1.25f,
        CustomTokens = new Dictionary<string, MacColor>
        {
            ["brand.badge"] = MacColor.FromHex("#FF5A36"),
            ["brand.chip"] = MacColor.FromHex("#14B8A6")
        }
    });

// 3. 在业务控件中按名称读取自定义 Token（不区分大小写）
if (enterpriseTheme.TryGetToken("brand.badge", out MacColor badgeColor))
{
    Console.WriteLine($"自定义徽章色: {badgeColor}");
}
```

---

## 12. 零反射类名样式表：`MacStyle` 与 `MacStyleSheet`

当应用需要在多个页面之间复用一致的控件外观规则（如 `"primary"`、`"muted"`、`"card-title"`）时，可以使用零反射、完全兼容 NativeAOT 的 **`MacStyle`** 与 **`MacStyleSheet`**（`MacUI.Sharp.Theme`）：

- **灵活选择器**：支持按类名匹配（`MacStyle.ForClass("muted")`）、按控件类型匹配（`MacStyle.ForType<MacLabel>()`，默认包含派生类型，也可传 `matchDerivedTypes: false` 精确匹配）或**类型 + 类名组合匹配**（`MacStyle.ForType<MacLabel>("primary")`）；
- **强类型 Setter**：提供 `.Set(Action<MacElement>)` 与强类型 `.Set<TElement>(Action<TElement>)`，编译期即完成类型检查；
- **作用域自动生效与动态切换**：将样式表赋值给任意容器或窗口根节点的 **`element.StyleSheet`** 属性后，会通过非递归迭代（避免深树栈溢出）立即应用至整棵子树；之后新加入视觉树的节点，或动态调用 `AddClass` / `RemoveClass` / `ToggleClass` 时，会自动按祖先链顺序重新应用所有作用域样式表。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

var styleSheet = new MacStyleSheet()
    .Add(MacStyle.ForType<MacLabel>()
        .Set<MacLabel>(l => l.FontSize = 14f))
    .Add(MacStyle.ForClass("primary")
        .Set(e => e.Opacity = 0.95f))
    .Add(MacStyle.ForType<MacLabel>("primary")
        .Set<MacLabel>(l => l.Color = MacColor.FromHex("#00C2A8")))
    .Add(MacStyle.ForClass("muted")
        .Set(e => e.Opacity = 0.45f));

var panel = new MacStackPanel(MacOrientation.Vertical, spacing: 8f)
{
    StyleSheet = styleSheet // 赋值时立即生效，且后续新加入子控件与类名变化均自动重新匹配
};

var title = new MacLabel("品牌主标题");
title.AddClass("primary");

var subtitle = new MacLabel("辅助说明文本");
panel.AddRange(title, subtitle);

// 运行时动态切换类名，自动触发作用域样式表重算与重绘
subtitle.ToggleClass("muted", enabled: true);
Console.WriteLine($"subtitle 是否包含 muted 类: {subtitle.HasClass("muted")}, Opacity={subtitle.Opacity}");
subtitle.RemoveClass("muted");
```

---

## 13. 组合不透明度离屏合成：`MacElement.Opacity` 与 `SaveLayer`

在 2D 桌面界面中，对包含重叠子元素的复合容器（例如卡片叠加徽章、工具栏图标组或淡入淡出页面）直接逐个给子元素乘以 `0.5` Alpha 会导致**重叠区域透底变暗（Double-Darkening）**。

`MacElement.Render(IMacCanvas)` 在框架渲染层自动采用**双路径合成策略**：

- **复合容器组合成路径（`Children.Count > 0` 且 `Opacity < 0.999f`）**：自动调用一次 `canvas.SaveLayer(layerOpacity, Bounds)` 开辟离屏合成图层；期间容器自身与全部后代按正常内部不透明度绘制（`EffectiveOpacity` 自动排除当前已进入 `SaveLayer` 的祖先不透明度，绝不重复相乘），待子树绘制完毕后在 `canvas.Restore()` 中将整组画面以统一不透明度一次性混合至背景，彻底消除重叠透底伪影；
- **叶子控件零分配快路径（`Children.Count == 0`）**：直接走 `ApplyElementOpacity` 零离屏层快路径，兼顾极致性能与内存开销。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;

// 复合容器设置 Opacity = 0.5f 时自动启用单次 group SaveLayer 合成：
// 内部叠放的卡片底板、标签与状态徽章以统一 50% 透明度整体混合，绝不互相透底
var fadingOverlayCard = new MacCard("发布中…")
{
    Width = 280f,
    Padding = new MacThickness(16f),
    Content = new MacStackPanel(MacOrientation.Vertical, spacing: 6f)
        .AddRange(
            new MacLabel("正在上传构建产物…"),
            new MacProgressBar { Value = 68 })
}.WithOpacity(0.5f);
```

---

## 14. 声明式关键帧与故事板动画：`MacStoryboard`

除用于物理手势的 RK4 弹簧动画（`SpringAnimation`）外，`MacUI.Sharp.Animation` 提供完整的声明式时间线与多属性编排引擎 **`MacPropertyAnimation<T>`** 与 **`MacStoryboard`**：

- **零反射内置插值器（`MacInterpolators`）**：原生支持 `float`、`double`、`int`、`MacColor`、`MacPoint`、`MacSize`、`MacRect`、`MacThickness` 与 `MacTransform2D`（保留弹性过冲曲线并防御 `NaN`/`Infinity`）；
- **多停靠点关键帧（`MacKeyFrame<T>`）**：通过 `AddKeyFrame(progress, value, easing)` 添加任意数量关键帧（自动按 `Progress ∈ [0..1]` 稳定排序），每段均可指定内置 `MacEasingType` 或自定义 `Func<double, double>` 缓动曲线，并支持 `DelaySeconds`、`RepeatCount`（`<= 0` 表示无限循环）与 `AutoReverse` 往返播放；
- **并行与顺序编排（`MacStoryboardMode`）**：
  - `MacStoryboardMode.Parallel`：全部子动画同步推进，适合“淡入 + 位移 + 缩放”复合入场；
  - `MacStoryboardMode.Sequential`：子动画严格按顺序依次接力播放，并在帧间自动结转剩余时间（Overflow Carry-over），保证总时长丝毫不漂移；
- **无缝时钟集成与无障碍动效降级**：调用 `storyboard.Begin(windowRoot.AnimationClock)` 自动随窗口帧循环推进，`Pause()` 时立即解绑时钟保持零空闲 CPU，`Resume()` / `Stop()` / `Dispose()` 生命周期清晰；当用户开启 **`MacConfig.ReduceMotion = true`** 或关闭 `MacConfig.AnimationEnabled` 时，所有动画与故事板会自动瞬时定格到终态并触发 `Completed`。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

var heroCard = new MacCard("Welcome") { Width = 320f, Opacity = 0f };
var windowRoot = new MacWindowRoot { Content = heroCard };

// 1. 多停靠点关键帧动画（透明度 0 -> 1.0 -> 0.85 -> 1.0 柔和呼吸）
var fadeKeyFrames = new MacPropertyAnimation<float>
{
    DurationSeconds = 0.45,
    Setter = value => heroCard.Opacity = value
}
    .AddKeyFrame(0.0, 0f)
    .AddKeyFrame(0.6, 1.0f, MacEasingType.EaseOutCubic)
    .AddKeyFrame(1.0, 1.0f, MacEasingType.AppleDefault);

// 2. MacTransform2D 2D 变换补间（从下方 18 DIP 缩放 0.94 平滑落位至原位）
var slideUpAnim = new MacPropertyAnimation<MacTransform2D>(
    from: new MacTransform2D(translateY: 18f, scaleX: 0.94f, scaleY: 0.94f),
    to: MacTransform2D.Identity,
    durationSeconds: 0.45,
    setter: transform => heroCard.RenderTransform = transform,
    easing: t => EasingCurves.Evaluate(t, MacEasingType.EaseOutCubic));

// 3. 并行故事板：透明度与位移缩放同时执行，接入窗口 AnimationClock
var entranceBoard = new MacStoryboard { Mode = MacStoryboardMode.Parallel }
    .Add(fadeKeyFrames)
    .Add(slideUpAnim);

entranceBoard.Completed += () => Console.WriteLine("卡片复合入场动画完成！");
entranceBoard.Begin(windowRoot.AnimationClock);

// 4. 顺序故事板：支持 DelaySeconds、RepeatCount 与 AutoReverse，并可随时 Pause / Resume / Stop
var pulseDot = new MacLabel("●");
var sequenceBoard = new MacStoryboard { Mode = MacStoryboardMode.Sequential }
    .Add(new MacPropertyAnimation<float>(0.3f, 1.0f, durationSeconds: 0.35, v => pulseDot.Opacity = v)
    {
        AutoReverse = true,
        RepeatCount = 2
    })
    .Add(new MacPropertyAnimation<MacColor>(
        from: MacColor.FromHex("#007AFF"),
        to: MacColor.FromHex("#34C759"),
        durationSeconds: 0.25,
        setter: c => pulseDot.Color = c));

sequenceBoard.Begin(windowRoot.AnimationClock);
// 暂停与恢复：sequenceBoard.Pause(); sequenceBoard.Resume();
// 控件销毁或页面关闭时释放：entranceBoard.Dispose(); sequenceBoard.Dispose();
```

---

## 延伸阅读

- [菜单、悬停提示、溢出工具栏与浮层通知指南](./menus-and-overlays.md)
- [数据绑定、命令、路由事件与无障碍指南](./data-binding-and-popups.md)
- [性能模式、帧率解锁与渲染优化](./performance-and-frame-rate.md)
- [统一快捷封装指南（`MacApp` 与 `MacConfig`）](./unified-helpers.md)
- [125 控件百科指南](./controls-guide.md)
- [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md#_2-多语言国际化引擎-maclocalization)
- [核心架构与渲染API](../development/architecture.md)
