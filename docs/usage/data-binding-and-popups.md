# 数据绑定、校验、弹出层与虚拟化引擎指南

本文档介绍 **MacUI.Sharp** 核心基础设施层的完整用法，涵盖响应式属性与双向绑定（`MacObservableProperty<T>`）、可观察集合（`MacObservableList<T>`）、命令模式（`MacRelayCommand`）、表单校验引擎（`MacValidator<T>`）、视口自适应弹出层（`MacPopupLayer` & `PopupPositioner`）、十万行级 O(1) 虚拟化视口（`MacVirtualizingViewport`）、跨平台剪贴板抽象（`IMacClipboard`）以及图像数据源管线（`MacImageSource`）。

所有核心引擎均完全兼容 `.NET Framework 4.8` 与 `.NET 8 / 9 / 10 / 11`，零外部重型框架依赖，可在 Windows、Linux 以及无头单元测试环境中确定性运行。

---

## 目录

1. [响应式属性与双向绑定：`MacObservableProperty<T>`](#_1-响应式属性与双向绑定-macobservableproperty-t)
2. [可观察集合：`MacObservableList<T>`](#_2-可观察集合-macobservablelist-t)
3. [命令模式：`IMacCommand` / `MacRelayCommand` / `MacRelayCommand<T>`](#_3-命令模式-imaccommand-macrelaycommand-macrelaycommand-t)
4. [声明式表单校验：`MacValidator<T>` 与 `MacValidationRules`](#_4-声明式表单校验-macvalidator-t-与-macvalidationrules)
5. [智能弹出层与自动翻转定位：`MacPopupLayer` & `PopupPositioner`](#_5-智能弹出层与自动翻转定位-macpopuplayer-popuppositioner)
6. [十万行 O(1) 虚拟化引擎：`MacVirtualizingViewport`](#_6-十万行-o-1-虚拟化引擎-macvirtualizingviewport)
7. [跨平台剪贴板：`IMacClipboard` 与 `InMemoryClipboard`](#_7-跨平台剪贴板-imacclipboard-与-inmemoryclipboard)
8. [图像数据源与 Skia 渲染API：`MacImageSource`](#_8-图像数据源与-skia-渲染api-macimagesource)

---

## 整体协作关系

```mermaid
flowchart LR
    VM["ViewModel 状态<br/>MacObservableProperty&lt;T&gt;<br/>MacObservableList&lt;T&gt;"] -->|Subscribe / BindTwoWay| UI["MacUI.Sharp 控件树"]
    VM -->|MacValidator&lt;T&gt;| Val["MacValidationResult<br/>Info / Warning / Error"]
    UI -->|MacRelayCommand| VM
    UI -->|锚点矩形 MacRect| Pos["PopupPositioner<br/>边缘翻转 & 视口钳制"]
    Pos --> Layer["MacPopupLayer<br/>Z-Order / LightDismiss / Esc"]
    Data["100,000+ 数据集"] --> Virt["MacVirtualizingViewport<br/>O(1) 可见切片计算"]
    Virt --> UI
    Img["MacImageSource<br/>PNG / JPEG / BGRA"] --> Cache["SkiaImageCache (LRU)"] --> UI
```

---

## 1. 响应式属性与双向绑定：`MacObservableProperty<T>`

`MacObservableProperty<T>`（位于 `MacUI.Sharp.Binding`）同时实现了标准 `INotifyPropertyChanged` 与轻量级订阅模型，支持：

- **值变更过滤**：当新值与旧值相等时自动跳过通知，避免无效重绘；
- **可释放订阅（`Subscribe`）**：支持 `emitInitial: true` 立即同步首帧状态，并在 `Dispose()` 时安全退订；
- **防死循环双向绑定（`BindTwoWay`）**：内部通过重入锁卫（Re-entrancy Guard）保证 A ↔ B 同步绝不触发无限递归；
- **响应式派生计算（`Select` / `Combine`）**：自动跟踪上游属性变化，支持通过 `Detach()` 切断上游连接。

```csharp
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;

// 1. 定义响应式属性
var unitPrice = new MacObservableProperty<double>(299.0);
var quantity = new MacObservableProperty<int>(2);

// 2. 派生计算属性（Select 单源映射 & Combine 多源组合）
MacObservableProperty<double> total = unitPrice.Combine(quantity, (p, q) => p * q);
MacObservableProperty<string> totalText = total.Select(sum => $"合计：¥{sum:0.00}");

// 3. 绑定到界面标签（emitInitial: true 会立即设置初始文本）
var summaryLabel = new MacLabel();
using IDisposable labelSub = totalText.Subscribe(text => summaryLabel.Text = text, emitInitial: true);

// 4. 防循环双向绑定（例如主视图模型与设置抽屉临时状态双向同步）
var draftQuantity = new MacObservableProperty<int>(1);
using IDisposable twoWay = quantity.BindTwoWay(draftQuantity);
// 此时 draftQuantity.Value 已自动同步为 2

draftQuantity.Value = 4; // 自动回写 quantity.Value = 4，summaryLabel 自动更新为 "合计：¥1196.00"

// 5. 强类型变更事件（同时获取旧值与新值）
unitPrice.ValueChanged += (oldVal, newVal) =>
{
    Console.WriteLine($"单价已由 {oldVal} 调整为 {newVal}");
};

// 6. 页面卸载时断开派生属性与上游的连接
totalText.Detach();
total.Detach();
```

---

## 2. 可观察集合：`MacObservableList<T>`

`MacObservableList<T>` 实现 `IList<T>`、`IReadOnlyList<T>`、`INotifyCollectionChanged` 与 `INotifyPropertyChanged`，并在标准列表基础上补齐了桌面 UI 高频所需的批量操作，避免在批量导入或刷新数据时触发成百上千次逐项重排：

| 方法 | 作用 | 触发的 `CollectionChanged` 动作 |
| :--- | :--- | :--- |
| `Add(item)` / `Insert(index, item)` | 单项新增或插入 | `Add` |
| `AddRange(items)` | 批量追加（仅触发一次通知） | `Add`（批量） |
| `Replace(index, item)` / `list[i] = x` | 原地替换单项 | `Replace` |
| `Move(oldIndex, newIndex)` | 拖拽排序移动项 | `Move` |
| `Remove(item)` / `RemoveAt(index)` | 单项移除 | `Remove` |
| `RemoveAll(predicate)` | 按条件批量删除 | `Reset` |
| `Reset(items)` | 原子替换全部元素 | `Reset` |

```csharp
using System.Collections.Specialized;
using MacUI.Sharp.Binding;

var items = new MacObservableList<string>();

items.CollectionChanged += (_, e) =>
{
    Console.WriteLine($"集合动作: {e.Action}, 当前数量: {items.Count}");
};
items.Changed += () => Console.WriteLine("触发轻量视图失效刷新");

items.AddRange(new[] { "Macintosh HD", "Projects", "Downloads" }); // 仅触发 1 次 Add
items.Move(2, 0);                                                  // Downloads 移至首位
items[1] = "System Volume";                                        // 触发 Replace
items.Reset(new[] { "Workspace A", "Workspace B" });               // 触发 1 次 Reset
```

---

## 3. 命令模式：`IMacCommand` / `MacRelayCommand` / `MacRelayCommand<T>`

`IMacCommand` 继承自标准 `System.Windows.Input.ICommand`，并扩展了显式状态刷新方法 `NotifyCanExecuteChanged()`，便于按钮、工具栏与快捷键在业务条件变更时同步更新可用状态。

```csharp
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;

var isDirty = new MacObservableProperty<bool>(false);

// 无参命令
var saveCommand = new MacRelayCommand(
    execute: () =>
    {
        Console.WriteLine("正在保存文档...");
        isDirty.Value = false;
    },
    canExecute: () => isDirty.Value);

// 当状态变化时通知命令重新评估可执行性
using IDisposable dirtySub = isDirty.Subscribe(_ => saveCommand.NotifyCanExecuteChanged());

// 关联到按钮
var saveButton = new MacPushButton("保存", MacButtonVariant.Primary)
{
    IsEnabled = saveCommand.CanExecute()
};
saveCommand.CanExecuteChanged += (_, _) => saveButton.IsEnabled = saveCommand.CanExecute();
saveButton.Clicked += () => saveCommand.Execute();

// 强类型参数命令（自动做类型安全校验，类型不匹配时返回 false 不抛异常）
var deleteByIdCommand = new MacRelayCommand<int>(
    execute: id => Console.WriteLine($"删除记录 #{id}"),
    canExecute: id => id > 0);

if (deleteByIdCommand.CanExecute(42))
{
    deleteByIdCommand.Execute(42);
}
```

---

## 4. 声明式表单校验：`MacValidator<T>` 与 `MacValidationRules`

`MacValidator<T>` 支持链式注册多条带严重级别的校验规则（`Error` > `Warning` > `Info` > `None`），并产出不可变的 `MacValidationResult`（位于 `MacUI.Sharp.Abstractions`）。

- `Validate(value)`：评估全部规则并返回**最高严重级别**的失败结果（遇到 `Error` 立即短路），全部通过时返回 `MacValidationResult.Success`；
- `ValidateAll(value)`：返回所有未通过规则的完整列表，适合表单底部的多错误汇总展示。

### 内置规则表（`MacValidationRules`）

| 规则方法 | 说明 |
| :--- | :--- |
| `Required()` | 字符串非 `null`、非空且非纯空白 |
| `MinLength(int min)` | 字符串长度至少为 `min` |
| `MaxLength(int max)` | 字符串长度不超过 `max` |
| `Range<T>(T min, T max)` | 数值/可比较类型位于闭区间 `[min, max]` 内 |
| `Email()` | RFC 风格邮箱语法校验（单 `@`、合法域名标签与 TLD/Punycode，防空白控制字符） |
| `Pattern(string regex, RegexOptions)` | 预编译正则表达式匹配（内置 1 秒超时防护 ReDoS） |

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;

var emailValidator = new MacValidator<string?>()
    .AddRule(MacValidationRules.Required(), "邮箱地址不能为空", MacValidationSeverity.Error)
    .AddRule(MacValidationRules.Email(), "请输入合法的电子邮箱格式", MacValidationSeverity.Error)
    .AddRule(s => s != null && !s.EndsWith("@temp.test", StringComparison.OrdinalIgnoreCase),
             "不建议使用临时邮箱地址", MacValidationSeverity.Warning);

MacValidationResult result = emailValidator.Validate("dev@apple.com");
Console.WriteLine($"通过: {result.IsValid}, 级别: {result.Severity}");

// 获取全部失败原因
IReadOnlyList<MacValidationResult> allIssues = emailValidator.ValidateAll("bad");
foreach (MacValidationResult issue in allIssues)
{
    Console.WriteLine($"[{issue.Severity}] {issue.Message}");
}

// 数值范围校验
var portValidator = new MacValidator<int>()
    .AddRule(MacValidationRules.Range(1, 65535), "端口号必须在 1 到 65535 之间");
```

---

## 5. 智能弹出层与自动翻转定位：`MacPopupLayer` & `PopupPositioner`

### 5.1 `PopupPositioner.CalculateBounds`

`PopupPositioner`（位于 `MacUI.Sharp.Overlay`）为下拉菜单、气泡卡片、颜色选择器、悬浮提示提供纯函数式坐标定位：

1. **主轴自动翻转**：当首选 `BottomStart` 超出视口下边界且上方空间更充足时，自动翻转为 `TopStart`；同理 `RightStart` 溢出右侧时自动翻转为 `LeftStart`；
2. **安全边距钳制（Viewport Clamping）**：保证弹出层始终落在 `[viewport + margin]` 安全区域内，超大弹窗自动收缩以适配视口；
3. **返回最终落位方向**：重载方法支持通过 `out MacPopupPlacement resolvedPlacement` 获取翻转后的真实方向（可用于绘制正确的 Popover 箭头朝向）。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;

var viewport = new MacRect(0f, 0f, 1280f, 800f);
var anchorButtonBounds = new MacRect(1120f, 740f, 120f, 30f);
var menuSize = new MacSize(220f, 180f);

MacRect popupBounds = PopupPositioner.CalculateBounds(
    anchor: anchorButtonBounds,
    popupSize: menuSize,
    viewport: viewport,
    placement: MacPopupPlacement.BottomStart,
    offset: 6f,
    margin: 8f,
    out MacPopupPlacement resolved);

// 由于按钮贴近窗口底边与右边：
// resolved 自动翻转为 MacPopupPlacement.TopStart，且 X 坐标自动向左钳制不超出 1280 - 8
Console.WriteLine($"最终位置: {popupBounds}, 实际方向: {resolved}");
```

### 5.2 `MacPopupLayer`

`MacPopupLayer` 是全视口浮层宿主，按 Z-Order 堆栈管理任意数量的并发弹出层（例如主菜单 → 二级子菜单）：

- **自顶向下命中测试（HitTest）**：最顶层弹窗优先响应点击；
- **点击外部轻关闭（`lightDismiss: true`）**：点击弹窗之外时自动关闭所有位于点击目标之上的轻关闭浮层；
- **`Escape` 键逐级关闭（`closeOnEscape: true`）**：按下 Esc 关闭最顶层弹窗并标记 `e.Handled = true`；
- **生命周期钩子**：提供 `PopupOpened`、`PopupClosed` 以及每个 `MacPopupEntry` 独立的 `onClosed` 回调。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;

var popupLayer = new MacPopupLayer { ViewportMargin = 10f };

var menuContent = new MacCard("快捷操作")
{
    Width = 220f,
    Content = new MacStackPanel(MacOrientation.Vertical, spacing: 6f)
        .AddRange(
            new MacPushButton("新建文件夹", MacButtonVariant.Borderless),
            new MacPushButton("复制路径", MacButtonVariant.Borderless))
};

// 锚定到按钮底部弹出
MacPopupEntry entry = popupLayer.Open(
    content: menuContent,
    anchor: triggerButton.Bounds,
    placement: MacPopupPlacement.BottomStart,
    offset: 6f,
    lightDismiss: true,
    closeOnEscape: true,
    onClosed: () => Console.WriteLine("菜单已关闭"));

// 窗口尺寸变化时自动重新计算全部弹窗位置
popupLayer.RepositionAll();

// 程序化关闭最顶层或全部弹窗
popupLayer.CloseTop();
popupLayer.CloseAll();
```

---

## 6. 十万行 O(1) 虚拟化引擎：`MacVirtualizingViewport`

在渲染包含 100,000+ 行记录的大型表格、日志面板或文件列表时，直接实例化所有行控件会导致严重内存与布局瓶颈。`MacVirtualizingViewport`（位于 `MacUI.Sharp.Data`）提供**零分配、纯数学**的可见区间切片计算：

- **固定行高 `ComputeFixedHeightRange`**：严格 **O(1)** 常数时间复杂度，轻松支撑百万行瞬时滚动；
- **动态行高 `ComputeVariableHeightRange`**：零堆分配线性扫描；
- **前缀和二分 `ComputeVariableHeightRangeFromPrefixSums`**：基于累加行底坐标数组，以 **O(log n)** 对数时间定位可见区间；
- **缓冲区预渲染（`overscan`）**：在视口上下方额外保留若干缓冲行，消除高速惯性滚动时的白边闪烁。

```csharp
using MacUI.Sharp.Data;

const int totalRows = 100_000;
const float rowHeight = 32f;
const float viewportHeight = 640f;
float currentScrollY = 1_600_000f; // 滚动到第 50,000 行附近

// O(1) 常数时间计算可见切片（含上下各 3 行 overscan）
MacVisibleRange range = MacVirtualizingViewport.ComputeFixedHeightRange(
    totalCount: totalRows,
    itemHeight: rowHeight,
    scrollOffsetY: currentScrollY,
    viewportHeight: viewportHeight,
    overscan: 3);

// 仅需绘制或布局 [range.StartIndex .. range.EndIndex]（仅约 26 行，而非 100,000 行！）
for (int i = range.StartIndex; i <= range.EndIndex; i++)
{
    float rowY = MacVirtualizingViewport.ComputeOffsetForIndex(i, rowHeight) - currentScrollY;
    // 在 Y = rowY 处绘制第 i 行内容...
}

// 鼠标点击 Y 坐标反查行索引
int clickedRow = MacVirtualizingViewport.ComputeIndexAtOffset(totalRows, rowHeight, currentScrollY + mouseY);
```

### 不等高行（O(log n) 前缀和二分）

```csharp
float[] rowHeights = { 28f, 52f, 36f, 80f, 44f };
float[] cumulativeBottoms = new float[rowHeights.Length];
float acc = 0f;
for (int i = 0; i < rowHeights.Length; i++)
{
    acc += rowHeights[i];
    cumulativeBottoms[i] = acc;
}

MacVisibleRange varRange = MacVirtualizingViewport.ComputeVariableHeightRangeFromPrefixSums(
    cumulativeBottoms: cumulativeBottoms,
    scrollOffsetY: 60f,
    viewportHeight: 120f,
    overscan: 1);
```

---

## 7. 跨平台剪贴板：`IMacClipboard` 与 `InMemoryClipboard`

`IMacClipboard`（位于 `MacUI.Sharp.Abstractions`）统一封装了文本读写接口，挂接在 `MacWindowRoot.Clipboard` 上。在桌面运行时可由平台宿主提供原生剪贴板实现，在无头渲染与自动化测试中默认使用线程安全的 `InMemoryClipboard`。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;

var root = new MacWindowRoot();

// 写入与读取剪贴板文本
root.Clipboard.SetText("MacUI.Sharp · Photorealistic macOS UI");

if (root.Clipboard.ContainsText())
{
    string? pasted = root.Clipboard.GetText();
    Console.WriteLine($"粘贴内容: {pasted}");
}

// 清空剪贴板
root.Clipboard.Clear();

// 在任意子控件内部可通过 MacWindowRoot.FindFor(this) 访问所属窗口剪贴板
IMacClipboard? activeClipboard = MacWindowRoot.FindFor(myTextField)?.Clipboard;
```

---

## 8. 图像数据源与 Skia 渲染API：`MacImageSource`

`MacImageSource`（位于 `MacUI.Sharp.Primitives`）是渲染器无关的不可变图像容器，内部自动分配唯一 `CacheId`（`Guid`），配合 `MacUI.Sharp.Skia` 中的 **`SkiaImageCache`**（线程安全有界 LRU 缓存，默认保留 128 张已解码 `SKImage` 并支持租约防并发释放）实现高性能图像渲染。

### 8.1 创建图像源的 4 种方式

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

// 1. 从本地文件加载（PNG / JPEG / WebP 等 Skia 支持的编码格式）
MacImageSource fromDisk = MacImageSource.FromFile("assets/wallpaper.png");

// 2. 从内存字节数组加载（内部防御性拷贝，线程安全不可变）
MacImageSource fromBytes = MacImageSource.FromBytes(pngByteArray, sourceName: "avatar.png");

// 3. 从原始 32 位预乘 BGRA 像素缓冲区加载（适合视频帧、自定义光栅图）
MacImageSource fromRaw = MacImageSource.FromBgraPixels(width: 64, height: 64, bgraPixels: buffer, sourceName: "frame");

// 4. 程序化生成苹果风格垂直渐变位图（常用于占位封面、动态壁纸与无头测试）
MacImageSource gradient = MacImageSource.CreateGradientBitmap(
    width: 256,
    height: 160,
    top: MacColor.FromHex("#007AFF"),
    bottom: MacColor.FromHex("#AF52DE"),
    sourceName: "tahoe-gradient");
```

### 8.2 在 `MacImage` 与 `MacImagePreview` 中展示图像

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

// 圆角超椭圆（Squircle）裁剪的静态展示图片
var thumbnail = new MacImage(gradient, MacImageStretch.UniformToFill)
{
    Width = 220f,
    Height = 140f,
    CornerRadius = new MacCornerRadius(14f),
    UseSquircle = true
};

// macOS Quick Look 风格全屏灯箱预览（支持 0.25x~5.0x 滚轮/按钮缩放、90° 旋转、拖拽平移与 Esc 关闭）
var lightbox = new MacImagePreview(gradient, title: "Liquid Glass 壁纸预览");
lightbox.DismissRequested += () => root.DismissOverlay();

// 在任意时刻打开预览浮层
root.ShowOverlay(lightbox);
```

### 8.3 管理 `SkiaImageCache`（高级场景）

`SkiaMacCanvas` 默认共享 `SkiaImageCache.Shared`（最大 128 项 LRU）。如果你需要在相册或批量导出工具中手动清理特定大图缓存或使用独立缓存实例：

```csharp
using MacUI.Sharp.Skia;

// 手动驱逐某张不再使用的大图
SkiaImageCache.Shared.Remove(fromDisk.CacheId);

// 或为离屏批处理任务创建独立有界缓存（离开 using 作用域自动释放全部 SKImage）
using var isolatedCache = new SkiaImageCache(maxEntries: 32);
```
