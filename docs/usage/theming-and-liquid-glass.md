# 主题系统与 Liquid Glass 材质指南

MacUI.Sharp 完整内置 Apple Human Interface Guidelines (HIG) 色彩、字号与材质体系，原生支持 **浅色 / 深色外观**、**Classic（macOS Sequoia 经典磨砂）** 与 **Liquid Glass（macOS 26 液态玻璃）** 双视觉代际、**8 种苹果系统强调色**，以及基于 **OKLCH 感知均匀色彩空间** 的动态派生引擎。

---

## 1. 快速切换外观、视觉代际与强调色

`MacTheme` 是不可变对象，可通过预设静态属性、工厂方法 `MacTheme.Create(...)` 或链式变换方法 `WithMode` / `WithStyle` / `WithAccent` 实时派生新主题，并将其赋给根窗口或任意子树元素：

```csharp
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
```

### 局部主题覆写（Nested Theme Scope）

每个 `MacElement` 都拥有 `LocalTheme`（可为 `null`，亦可通过 `.WithTheme(...)` 链式配置）与 `EffectiveTheme`（自动沿父链继承）。你可以为页面中的某个预览卡片或深色工具面板单独指定主题，而不影响整个窗口：

```csharp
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
| 窗口圆角（`WindowCornerRadius`） | `12pt` 经典超椭圆 | `18pt` 柔和流线大曲率超椭圆 |
| 卡片圆角（`CardCornerRadius`） | `10pt` | `16pt` |
| 控件圆角（`ControlCornerRadius`） | `6pt` | `10pt` |
| 表面材质与景深 | 细微渐变表面 + 克制外阴影 + 1px 柔和分隔线 | 高斯背景模糊（`DrawBackdropBlur`）+ 顶部高光镜面边（`TopSpecularHighlight`）+ 半透明微噪点玻璃质感 |
| 侧边栏与工具栏 | 经典半透明 Vibrancy 磨砂材质 | 悬浮玻璃面板，增强边缘折射高光与层次浮起感 |
| 适用场景 | 高密度专业生产力工具、企业办公软件 | 现代创意工具、仪表盘、新一代 macOS 审美产品 |

```mermaid
flowchart LR
    Theme["MacTheme"] --> Mode["外观模式<br/>Light / Dark"]
    Theme --> Style["视觉代际<br/>Classic / LiquidGlass"]
    Theme --> Accent["强调色<br/>8 种 Apple Accent"]
    Accent --> Oklch["OKLCH 感知数学引擎<br/>OklchColorMath"]
    Oklch --> Hover["悬停 / 按压态色阶<br/>DeriveAccentShades"]
    Oklch --> Select["柔和选中高亮<br/>DeriveSelectionHighlight"]
    Oklch --> Focus["3pt 苹果焦点环<br/>DeriveFocusRing"]
```

---

## 3. 8 种苹果系统强调色（`MacAccentColor`）

MacUI.Sharp 原生内置全部 8 种 macOS 系统强调色，并在浅色与深色模式下分别遵循 Apple HIG 校准色值（避免高饱和颜色在深色背景下刺眼）：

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

## 4. OKLCH 感知色彩数学（`OklchColorMath`）

传统 RGB/HSL 调色存在严重的亮度感知失真（同样 50% 亮度的纯黄比纯蓝亮得多，且低饱和灰色与高饱和红粉色按同样系数拉亮会产生截然不同的视觉对比）。MacUI.Sharp 在 `MacUI.Sharp.Design` 中内置完整的 **sRGB ↔ Linear RGB ↔ LMS ↔ OKLab ↔ OKLCH** 转换引擎，并借助 `MathHelper.Cbrt` 在 `.NET 4.8` 与 `.NET 8–11` 上获得完全一致的浮点精度。

### 4.1 色彩转换与感知微调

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

### 4.2 选中高亮防过曝（ChromaCap 机制）

`OklchColorMath.DeriveSelectionHighlight(MacColor accent, bool isDark)` 会根据当前明暗模式计算柔和的列表/文本选中底色，并通过 **ChromaCap（色度上限钳制）** 解决经典配色难题：

- 当用户选择高饱和的 **Red / Pink / Orange** 时，ChromaCap 会将选中高亮背景的色度限制在柔和可读区间，防止文字前景可读性下降；
- 当用户选择低饱和的 **Graphite（石墨灰）** 时，原有极低色度不会被错误拉伸，依然保持纯粹的中性灰质感。

### 4.3 苹果焦点环色派生

`OklchColorMath.DeriveFocusRing(MacColor accent, bool isDark)` 自动从当前强调色生成柔和半透明的 3pt 外围焦点环色彩（即 `MacTheme.FocusRingColor`），所有输入控件在获得键盘焦点时均使用该令牌，确保跨主题的一致观感。

---

## 5. 动态语义色与排版体系

### 5.1 `MacDynamicColor`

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

### 5.2 Apple HIG 11 级排版字号（`MacTypographyRole`）

MacUI.Sharp 完整复刻 Apple HIG 的 11 级文本层次，直接通过 `MacTypography` 或 `theme.Typography` 获取对应的 `MacTextStyle`：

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

### 5.3 4 档控件尺寸规范（`ControlSize`）

通过 `ControlSizeMetrics` 获取不同紧凑度下的标准高度、字号与圆角（Classic / LiquidGlass）：

| 尺寸档位 (`ControlSize`) | 标准高度 (pt) | 字号 (pt) | Classic / LiquidGlass 圆角 | 适用界面密度 |
| :--- | :---: | :---: | :---: | :--- |
| `Mini` | 16 | 10 | `3.5pt` / `5pt` | 极高密度检查器（Inspector）、悬浮微工具面板 |
| `Small` | 20 | 11 | `4.5pt` / `7pt` | 工具栏次要控件、紧凑表格行内按钮 |
| `Regular` | 24 | 13 | `6pt` / `10pt` | macOS 默认桌面交互标准（绝大多数表单与对话窗） |
| `Large` | 32 | 14 | `8pt` / `12pt` | 突出主操作按钮、引导页与触控友好区域 |

---

## 6. 多语言国际化切换（`MacLocalization`）与内置控件联动

除外观主题外，桌面应用的本地化体验同样决定第一印象。MacUI.Sharp 在 `MacUI.Sharp.Localization` 中内置零依赖跨框架国际化引擎 **`MacLocalization`**，预置简体中文（`zh-CN`）与英文（`en-US`）完整词条，并支持运行时无重启热切换与自定义业务字典。

### 6.1 运行时热切换与自定义词典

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

### 6.2 内置核心控件自动国际化清单

当修改 `MacLocalization.Current.CurrentLanguage` 后，以下内置控件会自动读取对应语言的文案，无需逐个重写模板：

| 控件分类 | 自动联动控件 | 随语言变化的内置文案 |
| :--- | :--- | :--- |
| **日历与日期选择器** | `MacCalendar`, `MacDatePicker`, `MacDateRangePicker` | 1–12 月名、星期缩写（日–六 / Su–Sa）、年月标题（`2026年6月` / `June 2026`）、`今天 / Today`、`清除 / Clear`、区间天数汇总 |
| **文件对话框与上传** | `MacFileDialogView`, `MacFileUploadDragger` | 列标题（`名称 / 修改日期 / 大小 / 种类`）、侧栏分组（`个人收藏 / 位置`）、`新建文件夹`、`打开 / 保存 / 取消`、拖拽上传提示 |
| **表格、树与图表** | `MacDataGrid`, `MacTreeView`, `MacTreeDataGrid`, `MacTreeSelect`, `MacVirtualListView`, `MacChart` | `暂无数据 / No Data`、`总计 / Total`、搜索占位词、默认系列/扇区标签 |
| **弹窗、引导与专业控件** | `MacAlertDialog`, `MacTourOverlay`, `MacEmptyState`, `MacCodeEditor`, `MacPropertyGrid`, `MacKeyRecorder`, `MacCascader`, `MacColumnView`, `MacStatusBar`, `MacSearchField` | 默认确认/取消按钮、步骤进度（`第 1 / 4 步` / `1 / 4`）、`录制快捷键 / Record Shortcut`、`请选择... / Select...`、`正在处理... / Working...` |

更多多语言与专业控件用法请参阅 [专业开发控件、多语言与实验性 Genie 效果指南](./pro-controls-and-genie.md#2-多语言国际化引擎maclocalization)。

---

## 7. 材质与几何渲染缓存（`SquirclePathCache` 与 `FrostedGrainShaderCache`）

苹果风格界面在单帧内往往会绘制数十至上百个超椭圆（Squircle）圆角卡片、按钮与 Liquid Glass 磨砂玻璃面板。为了避免每帧重复构造原生 Skia 对象与 GPU 着色器，`MacUI.Sharp.Skia` 在 **`SkiaResourceCaches`** 中内置了两套线程安全的进程级资源缓存：

### 7.1 `SquirclePathCache`（超椭圆路径 LRU 缓存）

- **几何归一化与量化键值**：将任意矩形尺寸与四角圆角半径统一归一化到原点 `(0, 0, w, h)`，按 **`0.25 DIP`** 步进量化宽高与圆角（平滑度按 `0.01` 量化），显著提升同尺寸列表行、按钮与卡片的命中率；
- **有界 LRU 与租约保护**：全局共享实例 `SquirclePathCache.Shared` 默认上限 **`256` 项**（`DefaultMaxEntries`），超出后按 LRU 自动淘汰，并通过引用租约（Active Lease）确保并发线程正在借用路径时绝不会提前释放底层原生 `SKPath`；
- **零分配平移复用**：`SkiaMacCanvas` 调用 `CopyTranslatedTo` / `AddTranslatedTo` / `WithOriginPath` 直接将原点缓存路径平移到目标位置，消除每帧重复曲线求解与原生内存分配。

### 7.2 `FrostedGrainShaderCache`（磨砂微噪点着色器单例）

- Liquid Glass 与 macOS Vibrancy 磨砂面板在背景高斯模糊之上叠加了一层极细微的蚀刻玻璃颗粒（`NoiseOpacity`）。
- `FrostedGrainShaderCache` 通过 `Lazy<SKShader?>`（`ExecutionAndPublication` 线程安全模式）在进程生命周期内仅创建一次确定性 Perlin 分形噪声着色器（`BaseFrequencyX = 0.65f`、`BaseFrequencyY = 0.65f`、`NumOctaves = 1`、`Seed = 0f`），供全部 `SkiaMacCanvas` 实例零开销共享复用，既避免每帧重建 Shader 的 GPU 管线抖动，也保证相邻帧噪点稳定不闪烁。

```csharp
using MacUI.Sharp.Skia;

// 读取全局 Squircle 路径缓存命中统计（便于性能分析）
SquirclePathCache cache = SkiaResourceCaches.SharedSquircleCache;
Console.WriteLine($"Squircle Cache: {cache.EntryCount}/{cache.MaxEntries}, Hits={cache.CacheHits}, Misses={cache.CacheMisses}");

// 获取进程级共享磨砂玻璃 Perlin 噪点着色器（注意：切勿手动 Dispose 共享实例）
var sharedGrainShader = SkiaResourceCaches.GetFrostedGrainShader();
```
