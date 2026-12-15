# 数据绑定、事件交互、工作台持久化与无障碍指南

本文档介绍 **MacUI.Sharp**（**V0.8-RC4**）核心基础设施层的完整用法，涵盖响应式属性与全控件双向绑定（`MacObservableProperty<T>` / `MacBindableExtensions.BindTwoWay` / `MacBindingScope`）、可观察集合（`MacObservableList<T>`）、命令模式全控件覆盖（`IMacCommand` / `MacRelayCommand` / `MacAsyncRelayCommand`）、声明式表单校验（`MacValidator<T>` / `INotifyDataErrorInfo`）、统一隧道/冒泡路由事件（`MacRoutedEvent`）、按键和弦与鼠标绑定（`MacInputBindings`）、事务型撤销重做引擎（`MacUndoHistory`）、可拖拽停靠与 JSON 布局持久化（`MacDockWorkspace`）、强类型/POCO 属性检查器与真实弹窗编辑（`MacPropertyGrid`）、视口自适应弹出层（`MacPopupLayer` & `PopupPositioner`）、十万行级 O(1) 虚拟化视口（`MacVirtualizingViewport`）、跨平台剪贴板（`IMacClipboard`）、图像数据源与 Skia 渲染API（`MacImageSource`），以及完整的 **Windows UIA & Linux AT-SPI2 D-Bus 无障碍桥接体系**。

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
9. [全控件双向绑定与作用域：`MacBindableExtensions` 与 `MacBindingScope`](#_9-全控件双向绑定与作用域-macbindableextensions-与-macbindingscope)
10. [统一路由事件与按键和弦：`MacRoutedEvent` 与 `MacInputBindings`](#_10-统一路由事件与按键和弦-macroutedevent-与-macinputbindings)
11. [命令式撤销重做引擎：`MacUndoHistory`](#_11-命令式撤销重做引擎-macundohistory)
12. [拖拽停靠与布局持久化：`MacDockWorkspace`](#_12-拖拽停靠与布局持久化-macdockworkspace)
13. [强类型属性检查器与交互弹窗：`MacPropertyGrid`](#_13-强类型属性检查器与交互弹窗-macpropertygrid)
14. [全平台无障碍访问：Windows UIA 与 Linux AT-SPI2](#_14-全平台无障碍访问-windows-uia-与-linux-at-spi2)

---

## 整体协作关系

```mermaid
flowchart LR
    VM["ViewModel 状态<br/>MacBindableObject<br/>MacObservableProperty&lt;T&gt;<br/>MacObservableList&lt;T&gt;"] -->|BindTwoWay / MacBindingScope| UI["MacUI.Sharp 控件树"]
    VM -->|MacValidator&lt;T&gt;| Val["MacValidationResult<br/>Info / Warning / Error"]
    UI -->|ICommand / MacInputBindings| VM
    UI -->|Tunnel / Bubble / Direct| Route["MacRoutedEvent<br/>MacUndoHistory"]
    UI -->|锚点矩形 MacRect| Pos["PopupPositioner<br/>边缘翻转 & 视口钳制"]
    Pos --> Layer["MacPopupLayer<br/>Z-Order / LightDismiss / Esc"]
    UI -->|MacAccessibilityTreeBuilder| A11y["Windows UIA Patterns<br/>Linux AT-SPI2 D-Bus"]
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

### 3.1 `ICommand` 开关/选择控件全覆盖与异步命令（`MacAsyncRelayCommand`）

除 `MacPushButton` / `MacIconButton` 外，所有状态切换与单选控件——**`MacCheckBox`、`MacSwitch`、`MacToggleButton`、`MacRadioButton`**——均原生提供一致的 **`Command`** 与 **`CommandParameter`** 属性：

- **弱事件自动防泄漏**：内部通过弱监听器订阅 `ICommand.CanExecuteChanged`，控件脱离视觉树（`OnDetachedFromVisualTree`）时自动解绑，绝不因长生命周期 ViewModel 命令导致界面内存泄漏；
- **状态自动联动**：`CanExecute(CommandParameter)` 变化时自动同步控件的 `IsEnabled`，点击、键盘触发或调用 `Toggle()` / `Select()` 时自动执行命令；
- **防重入异步命令**：`MacAsyncRelayCommand` / `MacAsyncRelayCommand<T>` 默认在执行期间自动禁用重复点击（`IsRunning == true` 时 `CanExecute` 返回 `false`），支持 `CancellationToken` 协作取消（`Cancel()`）与 `onException` 统一错误回调。

```csharp
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;

bool canEditSettings = false;
var applyOptionCmd = new MacRelayCommand<string>(
    execute: option => Console.WriteLine($"已应用选项: {option}"),
    canExecute: _ => canEditSettings);

// 四类状态控件均原生支持 Command + CommandParameter
var agreeCheck = new MacCheckBox("同意协议") { Command = applyOptionCmd, CommandParameter = "terms" };
var darkSwitch = new MacSwitch(isOn: false, label: "深色模式") { Command = applyOptionCmd, CommandParameter = "dark" };
var pinToggle = new MacToggleButton("置顶窗口") { Command = applyOptionCmd, CommandParameter = "pin" };
var modeRadio = new MacRadioButton("高性能模式", groupName: "perf") { Command = applyOptionCmd, CommandParameter = "high" };

// 初始 canEditSettings == false -> 四个控件自动处于 IsEnabled == false
canEditSettings = true;
applyOptionCmd.NotifyCanExecuteChanged(); // 四个控件自动恢复可用，切换时触发命令

// 防重入异步命令（支持 Cancel() 协作取消）
var syncCmd = new MacAsyncRelayCommand(
    execute: async (CancellationToken ct) =>
    {
        await Task.Delay(500, ct);
        Console.WriteLine("云端配置同步完成");
    },
    onException: ex => Console.WriteLine($"同步失败: {ex.Message}"));

var syncButton = new MacPushButton("同步配置", MacButtonVariant.Primary) { Command = syncCmd };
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

---

## 9. 全控件双向绑定与作用域：`MacBindableExtensions` 与 `MacBindingScope`

`MacBindableExtensions`（`MacUI.Sharp.Binding`）为整个交互控件家族提供了一致的**防重入环路安全（Loop-safe）双向绑定扩展方法 `BindTwoWay`**，并可配合 **`MacBindingScope`** 统一管理所有订阅的生命周期（支持 `using var scope = new MacBindingScope()` 手动释放，或通过 `MacBindingScope.AttachTo(panel)` / `.DisposeWith(panel)` 在控件脱离视觉树时自动释放）。此外，`SubscribeProperty` 与 `BindValidation` 还会自动检测后台线程变更并通过 `MacDispatcher.Post` 封送回 UI 线程。

### 9.1 `BindTwoWay` 全控件支持清单

| 控件类型 | 绑定属性 | `MacObservableProperty<T>` 类型 | 配套单/双向 `INotifyPropertyChanged` 扩展 |
| :--- | :--- | :--- | :--- |
| `MacTextField` | `Text` | `MacObservableProperty<string>` | `BindText(...)` / `BindValidation(...)` |
| `MacTextArea` | `Text` | `MacObservableProperty<string>` | `BindText(...)` / `BindValidation(...)` |
| `MacCodeEditor` | `Text` | `MacObservableProperty<string>` | `BindText(...)` |
| `MacEditableComboBox` | `Text` / `SelectedIndex` | `MacObservableProperty<string>` / `<int>` | `BindText(...)` / `BindSelectedIndex(...)` |
| `MacAutoCompleteBox` | `Text` | `MacObservableProperty<string>` | `BindText(...)` |
| `MacNumericUpDown` | `Value` | `MacObservableProperty<double>` | `BindValue(...)` / `BindValidation(...)` |
| `MacSlider` | `Value` | `MacObservableProperty<double>` | `BindValue(...)` |
| `MacCheckBox` | `IsChecked` | `MacObservableProperty<bool>` | `BindChecked(...)` |
| `MacSwitch` | `IsOn` | `MacObservableProperty<bool>` | `BindIsOn(...)` |
| `MacToggleButton` | `IsChecked` | `MacObservableProperty<bool>` | `BindChecked(...)` |
| `MacRadioButton` | `IsSelected` | `MacObservableProperty<bool>` | `BindSelected(...)` |
| `MacSegmentedControl` | `SelectedIndex` | `MacObservableProperty<int>` | `BindSelectedIndex(...)` |
| `MacPopUpButton` / `MacComboBox` | `SelectedIndex` | `MacObservableProperty<int>` | `BindSelectedIndex(...)` |
| `MacTabStrip` | `SelectedIndex` | `MacObservableProperty<int>` | `BindSelectedIndex(...)` |
| `MacDatePicker` | `SelectedDate` | `MacObservableProperty<DateTime>` | `BindSelectedDate(...)` |
| `MacTimePicker` | `SelectedTime` | `MacObservableProperty<TimeSpan>` | `BindSelectedTime(...)` |
| `MacDateTimePicker` | `SelectedDateTime` | `MacObservableProperty<DateTime?>` | `BindSelectedDateTime(...)` |
| `MacColorWell` | `Color` | `MacObservableProperty<MacColor>` | `BindColor(...)` |

```csharp
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

using var scope = new MacBindingScope();

// 1. 日期时间、标签条、数值与颜色控件双向绑定
var scheduleAt = new MacObservableProperty<DateTime?>(new DateTime(2026, 6, 15, 14, 30, 0));
var dateTimePicker = new MacDateTimePicker();
dateTimePicker.BindTwoWay(scheduleAt, scope);

var activeTab = new MacObservableProperty<int>(0);
var tabStrip = new MacTabStrip()
    .AddTab(new MacTabStripItem("概览"))
    .AddTab(new MacTabStripItem("构建日志"));
tabStrip.BindTwoWay(activeTab, scope);

var fontSize = new MacObservableProperty<double>(14.0);
var numericUpDown = new MacNumericUpDown(minimum: 8, maximum: 48);
numericUpDown.BindTwoWay(fontSize, scope);

var brandColor = new MacObservableProperty<MacColor>(MacColor.FromHex("#007AFF"));
var colorWell = new MacColorWell();
colorWell.BindTwoWay(brandColor, scope);

// 2. 文本、代码、开关、单选与可编辑组合框双向绑定
var notes = new MacObservableProperty<string>("发布说明草稿");
var textArea = new MacTextArea();
textArea.BindTwoWay(notes, scope);

var sourceCode = new MacObservableProperty<string>("Console.WriteLine(\"Hello\");");
var codeEditor = new MacCodeEditor();
codeEditor.BindTwoWay(sourceCode, scope);

var autoSave = new MacObservableProperty<bool>(true);
var toggleButton = new MacToggleButton("自动保存");
toggleButton.BindTwoWay(autoSave, scope);

var useGpu = new MacObservableProperty<bool>(true);
var gpuRadio = new MacRadioButton("GPU 加速", groupName: "renderer");
gpuRadio.BindTwoWay(useGpu, scope);

var targetBranch = new MacObservableProperty<string>("main");
var branchCombo = new MacEditableComboBox().AddItem("main", "main").AddItem("dev", "dev");
branchCombo.BindTwoWay(targetBranch, scope);

var searchQuery = new MacObservableProperty<string>(string.Empty);
var autoComplete = new MacAutoCompleteBox("搜索符号…");
autoComplete.BindTwoWay(searchQuery, scope);

// 3. 也可直接把单个订阅绑定到页面容器的视觉树生命周期，面板移除时自动释放：
// textArea.BindTwoWay(notes).DisposeWith(formPanel);
```

### 9.2 基于 `MacBindableValidationObject` 的 `INotifyDataErrorInfo` 绑定

如果你偏好经典的 MVVM ViewModel 基类，可以直接继承 **`MacBindableObject`**（提供 `SetProperty`）或 **`MacBindableValidationObject`**（额外实现 `INotifyDataErrorInfo`），并调用 `BindValidation` 将字段错误实时映射到控件的红色校验光晕：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;

sealed class AccountViewModel : MacBindableValidationObject
{
    private string _email = string.Empty;

    public string Email
    {
        get => _email;
        set
        {
            if (SetProperty(ref _email, value))
            {
                bool ok = MacValidationRules.Email()(value);
                SetValidationResult(nameof(Email),
                    ok ? MacValidationResult.Success : MacValidationResult.Error("请输入有效邮箱"));
            }
        }
    }
}

var vm = new AccountViewModel();
var emailField = new MacTextField("name@example.com");

using var formScope = new MacBindingScope();
emailField.BindText(vm, nameof(AccountViewModel.Email), s => s.Email, (s, v) => s.Email = v)
    .DisposeWith(formScope);
emailField.BindValidation(vm, nameof(AccountViewModel.Email))
    .DisposeWith(formScope);
```

---

## 10. 统一路由事件与按键和弦：`MacRoutedEvent` 与 `MacInputBindings`

### 10.1 隧道 / 冒泡 / 直达路由事件（`MacRoutedEvent<TArgs>`）

`MacUI.Sharp.Input` 提供零反射、NativeAOT 安全的强类型路由事件体系，支持三种标准传播策略（`MacRoutingStrategy`）：

- **`Tunnel`（隧道预览）**：自窗口根节点逐层向下传递至目标元素，适合父容器统一拦截按键或点击（如 `MacRoutedEvents.PreviewKeyDown`、`PreviewPointerPressed`）；
- **`Bubble`（向上冒泡）**：自目标元素逐层向上传递至根节点，适合列表项或复合按钮向父级汇报交互（如 `MacRoutedEvents.KeyDown`、`PointerPressed`、`Click`）；
- **`Direct`（直接触发）**：仅在事件源本身触发（如 `MacRoutedEvents.GotFocus`、`LostFocus`）。

所有 `MacElement` 均提供 `AddHandler(routedEvent, handler, handledEventsToo: false)`、`RemoveHandler(...)` 与 `RaiseEvent(args)`。设置 `e.Handled = true` 会终止后续普通监听器（同时自动同步底层 `MacPointerEventArgs.Handled` / `MacKeyEventArgs.Handled`），而显式传入 `handledEventsToo: true` 的监听器仍可观察已处理事件用于日志或遥测。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;

// 注册自定义强类型路由事件（零反射，NativeAOT 安全）
MacRoutedEvent<MacRoutedEventArgs> itemActivated = MacRoutedEvents.Register<MacRoutedEventArgs>(
    name: "ItemActivated",
    routingStrategy: MacRoutingStrategy.Bubble,
    ownerType: typeof(MacStackPanel));

var container = new MacStackPanel(MacOrientation.Vertical, spacing: 8f);
var actionButton = new MacPushButton("提交");
container.AddChild(actionButton);

// 1. 隧道预览拦截（根节点 -> 子控件）
container.AddHandler(MacRoutedEvents.PreviewKeyDown, (_, e) =>
{
    Console.WriteLine($"隧道预览按键: {e.Key}, 原始源: {e.OriginalSource}");
});

// 2. 冒泡监听 + handledEventsToo 审计监听
container.AddHandler(itemActivated, (sender, e) =>
{
    Console.WriteLine($"容器收到冒泡事件，来源={e.OriginalSource}");
    e.Handled = true;
});
container.AddHandler(itemActivated, (_, e) =>
{
    Console.WriteLine($"审计监听（即使 Handled={e.Handled} 仍会触发）");
}, handledEventsToo: true);

// 触发路由事件
actionButton.RaiseEvent(new MacRoutedEventArgs(itemActivated));
```

### 10.2 按键和弦与鼠标命令绑定（`MacInputBindings` & `MacChordGestureRouter`）

`MacInputBindings` 支持类似 VS Code / Visual Studio 的**单步快捷键**（如 `"Ctrl+S"`）、**双步按键和弦**（如 `"Ctrl+K, Ctrl+C"`，同时兼容苹果符号 `"⌘K, ⌘C"`）以及**鼠标按键/双击/侧键绑定**（`MacMouseBinding`，支持 `XButton1` / `XButton2` 与 `ClickCount`）。每个控件可通过 `element.InputBindings` 声明局部绑定，并由 **`MacChordGestureRouter`** 统一管理前缀等待状态、超时过期（默认 `ChordTimeoutSeconds = 1.5`）与 `Escape` 取消：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Input;

var editor = new MacCodeEditor();

// 声明单步快捷键、双步和弦与鼠标侧键命令绑定
editor.InputBindings.Add(new MacKeyBinding(
    MacKeyChord.Parse("Ctrl+S"),
    new MacRelayCommand(() => Console.WriteLine("保存代码"))));

editor.InputBindings.Add(new MacKeyBinding(
    MacKeyChord.Parse("Ctrl+K, Ctrl+C"),
    new MacRelayCommand(() => Console.WriteLine("批量注释选中行"))));

editor.InputBindings.Add(new MacMouseBinding(
    button: MacPointerButton.XButton1,
    modifiers: MacKeyModifiers.None,
    clickCount: 1,
    command: new MacRelayCommand(() => Console.WriteLine("导航后退"))));

// 使用 MacChordGestureRouter 驱动输入事件与状态栏和弦提示
var chordRouter = new MacChordGestureRouter { ChordTimeoutSeconds = 1.5 };
chordRouter.PendingPrefixChanged += prefix =>
{
    Console.WriteLine(prefix.HasValue
        ? $"已按下 {prefix.Value.FormatDisplay(macSymbols: false)}，等待第二步按键…"
        : "和弦前缀已结束或取消");
};

// 按下 Ctrl+K 挂起前缀，1.5 秒内按下 Ctrl+C 即刻触发注释命令；按 Esc 则取消
chordRouter.ProcessKeyDown(new MacKeyEventArgs(MacKey.K, MacKeyModifiers.Control), editor.InputBindings);
chordRouter.ProcessKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control), editor.InputBindings);
```

---

## 11. 命令式撤销重做引擎：`MacUndoHistory`

不同于单文本框内部的文本快照栈，**`MacUndoHistory`**（`MacUI.Sharp.Core`）面向整个桌面应用或文档模型提供命令式撤销/重做历史管理：

- **可合并连续操作（`TryMerge`）**：实现 `IMacUndoableAction`（或传入 `MacDelegateUndoAction` 的 `tryMerge` 回调），可将滑块拖拽、连续移动图元等高频变更折叠为单条撤销记录；
- **嵌套原子事务（`BeginTransaction` / `CancelTransaction`）**：使用 `using (history.BeginTransaction("批量排版"))` 将多步操作打包为单个 `MacCompositeUndoAction`，撤销时严格按逆序回滚；出错或用户取消时调用 `CancelTransaction()` 立即逆序回滚并丢弃事务；
- **开箱即用的命令端点**：直接将 `history.UndoCommand` 与 `history.RedoCommand` 绑定到工具栏按钮或菜单项，`CanUndo` / `CanRedo` 与 `NextUndoDescription` / `NextRedoDescription` 自动同步更新，并支持 `MaxDepth`（默认 `100`）上限裁剪。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;

var history = new MacUndoHistory(maxDepth: 100);
double canvasZoom = 1.0;
string documentTitle = "未命名";

// 1. 直接将 UndoCommand / RedoCommand 绑定到界面按钮
var undoBtn = new MacPushButton("撤销") { Command = history.UndoCommand };
var redoBtn = new MacPushButton("重做") { Command = history.RedoCommand };

history.HistoryChanged += () =>
{
    undoBtn.Tooltip = history.NextUndoDescription is string u ? $"撤销：{u}" : "无可撤销操作";
    redoBtn.Tooltip = history.NextRedoDescription is string r ? $"重做：{r}" : "无可重做操作";
};

// 2. 执行并压栈单步委托操作
history.ExecuteAndPush(
    description: "缩放至 150%",
    execute: () => canvasZoom = 1.5,
    undo: () => canvasZoom = 1.0);

// 3. 嵌套事务：多步操作合并为单次原子撤销（按逆序回滚）
using (history.BeginTransaction("套用演示布局"))
{
    string oldTitle = documentTitle;
    history.ExecuteAndPush("修改标题", () => documentTitle = "演示文稿", () => documentTitle = oldTitle);
    history.ExecuteAndPush("重置缩放", () => canvasZoom = 1.0, () => canvasZoom = 1.5);
}

// 4. 事务出错时调用 CancelTransaction() 立即逆序撤销已执行步骤并丢弃记录
using (history.BeginTransaction("可回滚导入"))
{
    history.ExecuteAndPush("临时修改", () => documentTitle = "临时", () => documentTitle = "演示文稿");
    history.CancelTransaction(); // documentTitle 立刻恢复为 "演示文稿"
}

history.Undo(); // 一步撤销“套用演示布局”，标题与缩放同步还原
history.Redo(); // 一步重做“套用演示布局”
```

---

## 12. 拖拽停靠与布局持久化：`MacDockWorkspace`

`MacDockWorkspace` 还原 Apple Xcode 四区域停靠工作台（`MacDockZone.Left` 左侧导航、`Center` 中央多标签编辑器、`Right` 右侧检查器、`Bottom` 底部控制台），内置以下生产级能力：

- **交互式拖拽停靠**：默认开启 `AllowDragDocking = true`（单面板可通过 `MacDockPane.CanDrag = false` 锁定）。拖动面板标题栏或标签胶囊超出 `6 DIP` 阈值后，工作区实时按边缘热区（左 25% / 右 25% / 底 25% / 中 50%）绘制目标停靠高亮并由 `ActiveDragPane` / `ActiveDropZone` 反映；松手即调用停靠并触发 `PaneDocked` 与 `LayoutChanged`，也可程序化调用 `DockPane(id, targetZone)`。
- **跨 TFM / NativeAOT 安全的 JSON 布局持久化**：`SaveLayoutJson()` 将各区分割宽度/高度、折叠状态、每个面板的停靠区域/顺序/可见性以及各区活动标签序列化为带版本号（`version: 1`）的 JSON（.NET 8–11 使用零反射 `Utf8JsonWriter`，.NET 4.8 使用内置无依赖编解码器）；`RestoreLayoutJson(json)` 按 `Id` 优先、`Title` 回退还原整个工作区，遇到非法或损坏 JSON 时安全返回 `false` 而不抛异常或破坏现有状态。

```csharp
using System.IO;
using MacUI.Sharp.Controls;

var workspace = new MacDockWorkspace
{
    LeftWidth = 230f,
    RightWidth = 260f,
    BottomHeight = 180f,
    AllowDragDocking = true
};

workspace
    .AddPane(new MacDockPane("explorer", "资源管理器", new MacLabel("项目文件树"), MacDockZone.Left))
    .AddPane(new MacDockPane("editor-main", "Program.cs", new MacCodeEditor(), MacDockZone.Center))
    .AddPane(new MacDockPane("inspector", "属性检查器", new MacPropertyGrid(), MacDockZone.Right))
    .AddPane(new MacDockPane("terminal", "输出终端", new MacTextArea(), MacDockZone.Bottom));

workspace.PaneDocked += (pane, zone) =>
    Console.WriteLine($"面板 [{pane.Title}] 已停靠至 {zone}");

workspace.LayoutChanged += () =>
{
    // 随时将最新工作区布局快照保存到本地配置
    string snapshotJson = workspace.SaveLayoutJson();
    File.WriteAllText("workspace-layout.json", snapshotJson);
};

// 程序化停靠与折叠区域
workspace.DockPane("terminal", MacDockZone.Right);
workspace.SetZoneVisibility(MacDockZone.Bottom, false);

// 下次启动应用时无损恢复布局
if (File.Exists("workspace-layout.json"))
{
    bool restored = workspace.RestoreLayoutJson(File.ReadAllText("workspace-layout.json"));
    Console.WriteLine($"工作区布局恢复结果: {restored}");
}
```

---

## 13. 强类型属性检查器与交互弹窗：`MacPropertyGrid`

`MacPropertyGrid` 提供 Xcode Inspector 风格的双栏属性检查器，支持搜索过滤、可折叠分组与底部说明栏，并在 V0.8 中补齐了两套数据绑定入口与真实的浮层弹窗编辑器：

1. **零反射强类型绑定（`BindTarget<T>` — 推荐，100% NativeAOT / Trimming 安全）**：通过 `MacPropertyDescriptor<T>` 显式声明每行属性的 `Getter` / `Setter`、分组、范围与可选项，支持实时写回，并在外部模型变更时调用 `RefreshValues()` 同步界面。
2. **POCO 反射自动绑定（`BindObject`）**：直接传入任意 C# 对象，自动解析 `System.ComponentModel` 特性（`[Category]`、`[DisplayName]`、`[Description]`、`[Browsable(false)]`、`[ReadOnly(true)]`），自动将 `bool` / 数值 / `string` / `enum` / `MacColor` 映射至对应行编辑器（.NET 8+ 标注 `[RequiresUnreferencedCode]`，NativeAOT 场景请改用 `BindTarget<T>`）。
3. **真实 Enum 下拉菜单与 Color 拾色器弹窗**：
   - 点击 `MacPropertyKind.Enum` / `Choice` 行（或调用 `OpenChoicePopup(item)`）会在 `MacPopupLayer` 中弹出毛玻璃 **`MacContextMenu`**（`ActiveChoiceMenu`），点选即实时写回模型并自动关闭；
   - 点击 `MacPropertyKind.Color` 行（或调用 `OpenColorPopup(item)`）会弹出带箭头的 **`MacPopover`** 内嵌完整 **`MacColorPicker`**（`ActiveColorPicker`），拖拽色板实时写回模型，控件脱离视觉树时自动关闭（也可手动调用 `CloseActivePopup()`）。

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

sealed class LayerSettings
{
    public string Title { get; set; } = "Hero Card";
    public double Opacity { get; set; } = 85.0;
    public bool Visible { get; set; } = true;
    public string Material { get; set; } = "LiquidGlass";
    public MacColor Tint { get; set; } = MacColor.FromHex("#007AFF");
}

var settings = new LayerSettings();
var propertyGrid = new MacPropertyGrid
{
    ShowSearchBox = true,
    ShowDescriptionFooter = true
};

// 推荐：零反射、NativeAOT 安全的强类型 BindTarget<T>
propertyGrid.BindTarget(settings, new MacPropertyDescriptor<LayerSettings>[]
{
    new("Title", "图层名称", "常规", MacPropertyKind.Text,
        t => t.Title, (t, v) => t.Title = v?.ToString() ?? string.Empty,
        description: "显示在图层列表中的标题"),
    new("Visible", "可见", "常规", MacPropertyKind.Toggle,
        t => t.Visible, (t, v) => t.Visible = v is bool b && b),
    new("Opacity", "不透明度", "外观", MacPropertyKind.Slider,
        t => t.Opacity, (t, v) => t.Opacity = v is double d ? d : v is float f ? f : 100.0,
        min: 0, max: 100, step: 5),
    new("Material", "表面材质", "外观", MacPropertyKind.Enum,
        t => t.Material, (t, v) => t.Material = v?.ToString() ?? "Classic",
        options: new[] { "Classic", "LiquidGlass", "HighContrast" }),
    new("Tint", "主题色调", "外观", MacPropertyKind.Color,
        t => t.Tint, (t, v) => { if (v is MacColor c) t.Tint = c; })
});

// 外部业务代码修改模型后同步回检查器界面
settings.Title = "Updated Card";
propertyGrid.RefreshValues();

// 若为非裁剪常规桌面项目，也可一行绑定任意 POCO：
// propertyGrid.BindObject(myPocoObject);

// 挂入 MacWindowRoot 后，点击 Enum / Color 行会自动弹出 MacContextMenu / MacColorPicker，
// 也可程序化打开或关闭当前弹窗：
// propertyGrid.OpenChoicePopup(propertyGrid.FindItem("Material")!);
// propertyGrid.OpenColorPopup(propertyGrid.FindItem("Tint")!);
// propertyGrid.CloseActivePopup();
```

---

## 14. 全平台无障碍访问：Windows UIA 与 Linux AT-SPI2

MacUI.Sharp 提供了一套统一的跨平台无障碍（Accessibility）架构，无需引入第三方辅助功能依赖，同时覆盖 Windows 与 Linux（X11 / 原生 Wayland）及 `.NET 4.8` 与 `.NET 8–11`（含 NativeAOT）：

```mermaid
flowchart LR
    Tree["MacElement 视觉树<br/>AccessibilityName / HelpText<br/>GetAccessibilityRole / Value / Checked"] --> Builder["MacAccessibilityTreeBuilder<br/>IMacAccessibilityProvider<br/>IMacAccessibilityActionProvider"]
    Builder --> Win["Windows UI Automation<br/>Win32AccessibilityProvider<br/>WM_GETOBJECT + ComWrappers / COM<br/>Invoke / Toggle / Value / RangeValue"]
    Builder --> Lin["Linux AT-SPI2 D-Bus 桥接<br/>LinuxAccessibilityBridge<br/>AtSpiAccessibleNode + 状态集<br/>/org/a11y/atspi/accessible/{id}"]
```

### 14.1 跨平台无障碍桥接能力一览

| 平台 | 桥接实现 | 核心协议与交互模式 | 典型屏幕阅读器 / 工具 |
| :--- | :--- | :--- | :--- |
| **核心抽象层** | `MacAccessibilityTreeBuilder` | 生成不可变 `MacAccessibilityNode` 快照（26 种 `MacAccessibilityRole`）、坐标命中测试、焦点查询，并通过 `IMacAccessibilityActionProvider` 执行聚焦、激活、切换、写值与范围调节 | 跨平台无头自动化测试 |
| **Windows（Win32）** | `Win32AccessibilityProvider` | 响应 `WM_GETOBJECT`（`UiaRootObjectId = -25`）并调用 `uiautomationcore.dll`；**.NET 4.8** 使用标准 COM，**.NET 8–11** 使用 NativeAOT 安全的手工 `ComWrappers` 虚表；完整暴露 `IRawElementProviderSimple` / `Fragment` / `FragmentRoot` 与 UIA 交互模式（`Invoke`、`Toggle`、`Value`、`RangeValue` 等，映射 25+ 标准 `UIA_*ControlTypeId`），窗口销毁时通过 `Disconnect()` 安全断开 | Windows 讲述人（Narrator）、NVDA、Accessibility Insights / Inspect |
| **Linux（X11 / Wayland）** | `LinuxAccessibilityBridge` | 自动检测 `AT_SPI_BUS_ADDRESS` / `DBUS_SESSION_BUS_ADDRESS`（`IsAtSpiBusAvailable`），将 `MacAccessibilityNode` 投影为标准 AT-SPI2 角色（`frame`、`push-button`、`check-box`、`text`、`slider`、`page-tab-list` 等）、状态集（`visible`、`showing`、`enabled`、`sensitive`、`focusable`、`focused`、`checkable`、`checked`）与 D-Bus 对象路径（`/org/a11y/atspi/accessible/{RuntimeId}`），并提供 `BuildSnapshot()`、`HitTest()`、`GetFocusedNode()` 与 `ExportSummary()` | Orca 屏幕阅读器、Accerciser、AT-SPI2 自动化验证 |

### 14.2 为业务控件配置语义信息并验证无障碍树

所有内置控件已自动推导合理的角色、名称、值与勾选状态；对于纯图标按钮或自定义面板，建议补充 **`AccessibilityName`** 与 **`AccessibilityHelpText`**。在自定义控件中可覆写 `GetAccessibilityRole()`、`GetAccessibilityName()`、`GetAccessibilityValue()` 与 `GetAccessibilityCheckedState()`：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;

var publishBtn = new MacPushButton("发布版本", MacButtonVariant.Primary)
{
    AccessibilityName = "发布当前应用版本",
    AccessibilityHelpText = "将当前工作区打包并上传到发布通道"
};
var volumeSlider = new MacSlider { Minimum = 0, Maximum = 100, Value = 60, AccessibilityName = "输出音量" };
var autoUpdateCheck = new MacCheckBox("自动检查更新", isChecked: true);

var panel = new MacStackPanel(MacOrientation.Vertical, spacing: 10f)
    .AddRange(publishBtn, volumeSlider, autoUpdateCheck);

var root = new MacWindowRoot { Content = panel };
root.Measure(new MacSize(480f, 300f));
root.Arrange(new MacRect(0f, 0f, 480f, 300f));

// 1. 通过 MacAccessibilityTreeBuilder 构建快照并执行无障碍动作（与 Win32 UIA / Linux AT-SPI2 共用同一引擎）
var a11y = new MacAccessibilityTreeBuilder(root);
MacAccessibilityNode tree = a11y.BuildAccessibilityTree();
Console.WriteLine($"根窗口无障碍角色: {tree.Role}，子节点数: {tree.Children.Count}");

// 2. 模拟屏幕阅读器通过 RuntimeId 调节滑块数值与切换复选框
int sliderId = MacAccessibilityTreeBuilder.GetRuntimeId(volumeSlider);
a11y.SetAccessibilityNodeRangeValue(sliderId, 85.0); // volumeSlider.Value == 85.0

int checkId = MacAccessibilityTreeBuilder.GetRuntimeId(autoUpdateCheck);
a11y.ToggleAccessibilityNode(checkId);               // autoUpdateCheck.IsChecked == false

// 3. 在自定义控件中提供精确语义
sealed class MeterBadge : MacElement
{
    public int Percent { get; set; } = 72;

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.ProgressBar;
    public override string GetAccessibilityName() => AccessibilityName ?? "任务完成度";
    public override string? GetAccessibilityValue() => $"{Percent}%";
}
```

---

## 延伸阅读

- [菜单、悬停提示、溢出工具栏与浮层通知指南](./menus-and-overlays.md)
- [主题系统、Liquid Glass 材质、样式表与故事板动画](./theming-and-liquid-glass.md)
- [企业表格、树形表格与专业图表](./enterprise-data-and-charts.md)
- [Win32 & Linux (X11/Wayland) 平台后端架构](../development/platform-backends.md)
