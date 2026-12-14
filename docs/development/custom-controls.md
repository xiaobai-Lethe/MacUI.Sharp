# 自定义苹果风格控件开发指南

本指南面向 **MacUI.Sharp（V0.6-RC4）** 控件作者，系统演示如何开发具备真实苹果视觉质感（连续曲率 Squircle、Liquid Glass 毛玻璃、顶部高光边、弹簧物理动画、完整键鼠与焦点交互）的自定义控件，并介绍如何在自定义视觉中高效使用 `MacDrawingSurface`、`IMacVectorCanvas` 高级矢量渲染API、`MacVectorPath` 零分配路径缓存、`MacTextStyle` 高级排版能力，以及如何结合 `RecordingCanvas` 编写 100% 无头、确定性的单元测试。

---

## 1. 苹果原生控件的视觉构成要素

要让自绘控件在 Windows / Linux 上呈现“一眼 macOS”的精致度，建议遵循以下 5 条视觉黄金法则：

1. **使用 `EffectiveTheme` 而非硬编码颜色**：始终从当前 `EffectiveTheme` 读取前景/背景、强调色、焦点环色、圆角与 `IsLiquidGlass` 标志，自动获得浅色/深色与 8 种强调色支持。
2. **连续曲率超椭圆（Squircle）**：调用 `canvas.DrawRoundRect(..., squircle: true)` 与 `canvas.DrawShadow(..., squircle: true)`。
3. **材质分层**：
   - 先画**外投影**（`DrawShadow`，柔和多层次而非硬黑阴影）；
   - 再画**Liquid Glass 背景模糊**（`IsLiquidGlass` 时调用 `DrawBackdropBlur`）或 Classic 柔和渐变填充（`MacLinearGradientBrush.Vertical`）；
   - 再画**顶部 1px 镜面高光边**与极细外描边（Hairline Stroke）；
   - 最后绘制矢量图标与文字；获得焦点时补绘 3pt OKLCH 焦点环（`theme.FocusRingColor`）。
4. **物理弹簧过渡**：用 `SpringAnimation` 配合 `MacSprings.Snappy` / `MacSprings.Smooth` 驱动按压缩放、高亮过渡或展开动画，避免僵硬的瞬变。
5. **严格的画布状态平衡**：每一次 `canvas.Save()` 必须有且仅有一次配对的 `canvas.Restore()`，建议使用 `try / finally` 保护。

---

## 2. 实战：构建一个 `MacPillBadgeButton`（苹果胶囊徽章按钮）

下面我们编写一个支持悬停提亮、按压弹簧微缩放、Liquid Glass 材质和空格/回车触发的自定义胶囊按钮。

### 步骤一：继承 `MacElement` 并定义属性与弹簧状态

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MyApp.Controls;

public sealed class MacPillBadgeButton : MacElement
{
    private readonly SpringAnimation _pressSpring = new(MacSprings.Snappy, initialValue: 1.0);
    private bool _isHovered;
    private bool _isPressed;
    private string _text = "Action";
    private int _badgeCount;

    public MacPillBadgeButton()
    {
        IsFocusable = true;
        Cursor = MacCursorType.Hand;
    }

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value ?? string.Empty;
            InvalidateMeasure();
        }
    }

    public int BadgeCount
    {
        get => _badgeCount;
        set
        {
            if (_badgeCount == value) return;
            _badgeCount = Math.Max(0, value);
            InvalidateVisual();
        }
    }

    public event Action? Clicked;
}
```

### 步骤二：实现两阶段布局（`MeasureOverride`）

测量时根据文本长度与徽章尺寸返回合理的期望大小，遵循 Apple HIG 最小点击高度（标准高度 30–34pt）：

```csharp
    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        float estimatedTextWidth = Text.Length * 7.5f;
        float badgeWidth = BadgeCount > 0 ? 28f : 0f;
        float width = Math.Max(84f, 28f + estimatedTextWidth + badgeWidth);
        float height = 32f;
        return new MacSize(
            Math.Min(width, availableSize.Width),
            Math.Min(height, availableSize.Height));
    }
```

### 步骤三：接入指针、键盘与弹簧动画

当用户按下按钮时，目标缩放设为 `0.96`，松开时回弹至 `1.0`，并将步进回调注册到全局动画驱动器：

```csharp
    public override void OnPointerEntered(MacPointerEventArgs e)
    {
        _isHovered = true;
        InvalidateVisual();
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        _isHovered = false;
        _isPressed = false;
        _pressSpring.SetTarget(1.0);
        InvalidateVisual();
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (!IsEnabled || e.Button != MacPointerButton.Left) return;
        _isPressed = true;
        _pressSpring.SetTarget(0.96);
        e.Handled = true;
        InvalidateVisual();
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (!_isPressed) return;
        bool shouldFire = Bounds.Contains(e.Position);
        _isPressed = false;
        _pressSpring.SetTarget(1.0);
        e.Handled = true;
        InvalidateVisual();

        if (shouldFire && IsEnabled)
            Clicked?.Invoke();
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled) return;
        if (e.Key == MacKey.Space || e.Key == MacKey.Enter)
        {
            Clicked?.Invoke();
            e.Handled = true;
        }
    }

    public override bool HasActiveAnimation => !_pressSpring.IsSettled;

    public override void OnAnimationTick(double deltaTime)
    {
        if (!_pressSpring.IsSettled)
        {
            _pressSpring.Step(deltaTime);
            InvalidateVisual();
        }
    }
```

### 步骤四：按苹果视觉分层实现 `OnRender(IMacCanvas)`

```csharp
    protected override void OnRender(IMacCanvas canvas)
    {
        MacTheme theme = EffectiveTheme;
        MacRect rect = Bounds;
        if (rect.IsEmpty) return;

        float radiusVal = rect.Height * 0.5f;
        var corner = new MacCornerRadius(radiusVal);
        float scale = (float)_pressSpring.Value;

        canvas.Save();
        try
        {
            if (Math.Abs(scale - 1f) > 0.0005f)
            {
                canvas.Translate(rect.CenterX, rect.CenterY);
                canvas.Scale(scale, scale);
                canvas.Translate(-rect.CenterX, -rect.CenterY);
            }

            // 1. 柔和双层阴影
            canvas.DrawShadow(
                rect,
                corner,
                new MacBoxShadow(0f, 2f, 8f, 0f, MacColor.FromRgba(0, 0, 0, theme.IsDark ? 0.38 : 0.14)),
                squircle: true);

            // 2. 背景材质（Liquid Glass 或 Classic 渐变）
            if (theme.IsLiquidGlass)
            {
                MacColor tint = _isHovered
                    ? theme.AccentColor.WithOpacity(0.24)
                    : MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.12 : 0.58);

                var glass = new MacBackdropBlurStyle(
                    BlurRadius: 18f,
                    TintColor: tint,
                    SpecularBorderColor: MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.28 : 0.65),
                    BorderThickness: 1f,
                    NoiseOpacity: 0.025f,
                    TopSpecularHighlight: MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.42 : 0.85));

                canvas.DrawBackdropBlur(rect, corner, glass, squircle: true);
            }
            else
            {
                MacColor baseColor = theme.IsDark
                    ? MacColor.FromRgb(58, 58, 62)
                    : MacColor.FromRgb(255, 255, 255);
                if (_isHovered)
                    baseColor = theme.IsDark ? baseColor.Lighten(8) : baseColor.Darken(3);

                var brush = MacLinearGradientBrush.Vertical(baseColor.Lighten(4), baseColor.Darken(4));
                MacColor stroke = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, 0.16)
                    : MacColor.FromRgba(0, 0, 0, 0.14);

                canvas.DrawRoundRect(rect, corner, brush, stroke, 1f, squircle: true);
            }

            // 3. 键盘焦点环（苹果 3pt 外环）
            if (IsFocused)
            {
                canvas.DrawRoundRect(
                    rect.Inflate(2f, 2f),
                    new MacCornerRadius(radiusVal + 2f),
                    fill: null,
                    stroke: theme.FocusRingColor,
                    strokeWidth: 3f,
                    squircle: true);
            }

            // 4. 文本与右侧徽章
            MacColor fg = theme.IsDark ? MacColor.White : MacColor.FromRgb(29, 29, 31);
            var textStyle = new MacTextStyle(
                FontFamily: "SF Pro Text",
                FontSize: 13f,
                Weight: MacFontWeight.Medium,
                Color: fg,
                Alignment: BadgeCount > 0 ? MacTextAlignment.Start : MacTextAlignment.Center);

            var textRect = rect.Deflate(new MacThickness(14f, 0f, BadgeCount > 0 ? 34f : 14f, 0f));
            canvas.DrawText(Text, textRect, textStyle);

            if (BadgeCount > 0)
            {
                var badgeRect = new MacRect(rect.Right - 28f, rect.CenterY - 9f, 20f, 18f);
                canvas.DrawRoundRect(
                    badgeRect,
                    new MacCornerRadius(9f),
                    new MacSolidBrush(theme.AccentColor),
                    squircle: true);

                canvas.DrawText(
                    BadgeCount.ToString(),
                    badgeRect,
                    new MacTextStyle("SF Pro Text", 11f, MacFontWeight.SemiBold, Color: MacColor.White, Alignment: MacTextAlignment.Center));
            }
        }
        finally
        {
            canvas.Restore();
        }
    }
```

---

## 3. 自定义矢量视觉：`MacDrawingSurface` 与继承 `MacElement` 的选型

在 0.6 系列中，构建自定义 2D 矢量视觉通常有两条清晰的路径：直接使用内置的 **`MacDrawingSurface`**，或者像上一节那样**继承 `MacElement`**。两者均直接面向 `IMacCanvas` / `IMacVectorCanvas` 绘制，但在封装粒度与职责上各有侧重：

| 对比维度 | `MacDrawingSurface`（回调式画布控件） | 继承 `MacElement`（正式自定义控件） |
| :--- | :--- | :--- |
| **适用场景** | 音频波形、实时遥测示波器、CAD/矢量预览、自定义数据可视化、2D 粒子或时钟动效 | 可复用业务组件、交互式表单控件、具备特定焦点/键盘/无障碍语义的控件 |
| **绘制入口** | `OnDraw(IMacCanvas, MacRect)`、`OnAnimatedDraw(IMacCanvas, MacRect, double)`、`Drawing` 事件 | 覆写 `OnRender(IMacCanvas)` |
| **圆角与裁剪** | 默认开启 `ClipToBounds = true`，内置 `CornerRadius`、`UseSquircle`（默认 `true`）与 `Background` 填充 | 自行处理 `ClipRoundRect` 与背景绘制 |
| **动画驱动** | 设置 `IsAnimating = true` 自动挂载到 `MacWindowRoot.AnimationClock`，脱离视觉树或隐藏时自动注销时钟；提供 `ElapsedSeconds`、`StepAnimation(double)` 与 `ResetAnimation()` | 覆写 `HasActiveAnimation`、`GetNextAnimationWakeDelaySeconds()` 与 `OnAnimationTick(double)` |
| **布局与交互** | 遵循标准 `Width`/`Height` 或填充父级可用空间（无约束时回退 `240 × 160` DIP），适合纯展示或外接事件 | 完整掌控 `MeasureOverride`/`ArrangeOverride`、指针/键盘路由、焦点与无障碍角色 |

### 3.1 使用 `MacDrawingSurface` 快速构建静态与帧同步矢量画布

`MacDrawingSurface` 会按顺序完成圆角裁剪（可选 Squircle）、不透明度离屏层、`Background` 背景填充，再依次调用 `OnDraw`、`OnAnimatedDraw` 与 `Drawing`。对于静态或外部数据驱动的画面，使用 `OnDraw` 并在数据变化时调用 `RequestRedraw()` 即可保持零待机开销；对于连续帧动效，使用 `OnAnimatedDraw` 并切换 `IsAnimating` 控制启停：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Primitives;

// 1. 静态或按需重绘的矢量画布（OnDraw + RequestRedraw）
float threshold = 0.65f;
var staticMeter = new MacDrawingSurface
{
    Width = 260f,
    Height = 72f,
    CornerRadius = new MacCornerRadius(14f),
    UseSquircle = true,
    Background = new MacSolidBrush(MacColor.FromRgba(28, 28, 32, 0.92)),
    OnDraw = (canvas, bounds) =>
    {
        float fillW = (bounds.Width - 24f) * threshold;
        var trackRect = new MacRect(bounds.X + 12f, bounds.CenterY - 6f, bounds.Width - 24f, 12f);
        var fillRect = new MacRect(trackRect.X, trackRect.Y, fillW, trackRect.Height);

        canvas.DrawRoundRect(trackRect, new MacCornerRadius(6f), new MacSolidBrush(MacColor.FromRgba(255, 255, 255, 0.14)));
        canvas.DrawRoundRect(
            fillRect,
            new MacCornerRadius(6f),
            MacLinearGradientBrush.Horizontal(MacColor.FromRgb(10, 132, 255), MacColor.FromRgb(48, 209, 88)));
    }
};

// 数据更新后按需触发重绘：
threshold = 0.82f;
staticMeter.RequestRedraw();

// 2. 帧同步连续动画画布（OnAnimatedDraw + IsAnimating）
var scope = new MacDrawingSurface(
    onAnimatedDraw: (canvas, bounds, elapsedSeconds) =>
    {
        float phase = (float)(elapsedSeconds * 3.0);
        float midY = bounds.CenterY;
        float amplitude = bounds.Height * 0.30f;

        MacPoint prev = new(bounds.X + 12f, midY + (float)Math.Sin(phase) * amplitude);
        const int segments = 48;
        float stepX = (bounds.Width - 24f) / segments;
        for (int i = 1; i <= segments; i++)
        {
            float x = bounds.X + 12f + i * stepX;
            float y = midY + (float)Math.Sin(phase + i * 0.24f) * amplitude;
            var next = new MacPoint(x, y);
            canvas.DrawLine(prev, next, MacColor.FromRgb(56, 189, 248), strokeWidth: 2f, roundCap: true);
            prev = next;
        }
    },
    isAnimating: true)
{
    Width = 320f,
    Height = 140f,
    CornerRadius = new MacCornerRadius(16f),
    Background = new MacSolidBrush(MacColor.FromRgb(15, 23, 42))
};

// 暂停动画（自动从 AnimationClock 注销，恢复按需休眠）：
// scope.IsAnimating = false;
// 单元测试或离线导出时可精确步进时间：
// scope.ResetAnimation();
// scope.StepAnimation(0.5);
```

> **选型建议**：当你的视觉模块不需要自定义布局算法或独立控件类型时，优先使用 `MacDrawingSurface`，可显著减少样板代码；当需要封装对外属性、主题响应式交互态、焦点环与无障碍信息时，请继承 `MacElement`。

---

## 4. 使用 `IMacVectorCanvas` 高级矢量渲染API

为了保持核心层 `MacUI.Sharp` 对 `SkiaSharp` 零原生依赖，高级矢量绘制能力通过可选能力接口 `MacUI.Sharp.Abstractions.IMacVectorCanvas` 暴露。生产渲染后端 `SkiaMacCanvas` 与无头测试画布 `RecordingCanvas` 均已完整实现该接口。

在控件 `OnRender` 或 `MacDrawingSurface` 回调中，推荐通过**模式匹配**按需启用，并为不支持矢量扩展的极简画布提供安全降级：

| 接口方法 | 核心能力 | 典型用途 |
| :--- | :--- | :--- |
| `vector.ClipPath(MacVectorPath path)` | 任意矢量路径相交裁剪（遵循 `FillRule`：`NonZero` / `EvenOdd`） | 星形/六边形/镂空环形遮罩、仪表盘扇区裁切 |
| `vector.DrawPath(MacVectorPath path, MacBrush? fill, MacStrokeStyle? strokeStyle)` | 完整矢量描边与填充（线帽 `Cap`、连接 `Join`、斜接限制 `MiterLimit`、虚线 `DashPattern`/`DashPhase`、渐变描边 `Brush`） | 流动虚线连线、仪表弧线、渐变光轨、工程矢量线框 |
| `vector.ConcatMatrix(MacMatrix2D matrix)` | 拼接完整 2D 仿射矩阵（平移、缩放、旋转、X/Y 斜切与 `MacMatrix2D.Multiply` 组合） | 等轴测投影、斜切高光扫光、局部坐标系组合变换 |
| `vector.SaveLayer(float opacity, MacBlendMode blendMode, MacRect? bounds = null)` | 离屏混合模式合成层（支持 `Multiply`、`Screen`、`Overlay`、`Plus`、`SrcIn`、`DstIn` 等 12 种 `MacBlendMode`） | 发光叠加、正片叠底阴影、矢量遮罩合成 |

下面的实战示例演示了如何在自定义渲染中把四项能力安全组合在一起：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

public static class VectorGaugePainter
{
    // 静态预构建单位路径（详见第 5 节的零分配缓存实践）
    private static readonly MacVectorPath DiamondClip = new MacVectorPath()
        .MoveTo(60f, 6f)
        .LineTo(114f, 60f)
        .LineTo(60f, 114f)
        .LineTo(6f, 60f)
        .Close();

    private static readonly MacVectorPath WaveTrack = new MacVectorPath()
        .MoveTo(12f, 64f)
        .CubicTo(36f, 24f, 60f, 100f, 84f, 56f)
        .LineTo(108f, 36f);

    private static readonly MacVectorPath GlowBar = new MacVectorPath()
        .MoveTo(-18f, 0f)
        .LineTo(18f, 0f)
        .LineTo(18f, 120f)
        .LineTo(-18f, 120f)
        .Close();

    private static readonly float[] DashPattern = { 10f, 6f };

    public static void Render(IMacCanvas canvas, MacRect bounds, double elapsedSeconds)
    {
        if (bounds.IsEmpty) return;

        float scale = Math.Min(bounds.Width, bounds.Height) / 120f;
        if (scale <= 0.01f) return;

        // 统一将 120×120 设计坐标系居中映射到目标矩形
        canvas.Save();
        try
        {
            canvas.Translate(bounds.CenterX - 60f * scale, bounds.CenterY - 60f * scale);
            canvas.Scale(scale, scale);

            var strokeGradient = MacLinearGradientBrush.Horizontal(
                MacColor.FromRgb(56, 189, 248),
                MacColor.FromRgb(168, 85, 247));

            if (canvas is IMacVectorCanvas vector)
            {
                // 1. ClipPath：按菱形路径裁剪内部内容
                canvas.Save();
                try
                {
                    vector.ClipPath(DiamondClip);
                    canvas.DrawRect(
                        new MacRect(0f, 0f, 120f, 120f),
                        MacLinearGradientBrush.Vertical(
                            MacColor.FromRgb(24, 32, 56),
                            MacColor.FromRgb(12, 16, 30)));

                    // 2. DrawPath + MacStrokeStyle：渐变虚线 + 圆角线帽/拐角 + 动态 DashPhase
                    var dashedStyle = new MacStrokeStyle(
                        Width: 4f,
                        Cap: MacStrokeCap.Round,
                        Join: MacStrokeJoin.Round,
                        MiterLimit: 4f,
                        DashPattern: DashPattern,
                        DashPhase: -(float)(elapsedSeconds * 24.0),
                        Brush: strokeGradient);

                    vector.DrawPath(WaveTrack, fill: null, strokeStyle: dashedStyle);

                    // 3. SaveLayer(MacBlendMode.Screen) + ConcatMatrix(斜切扫光)
                    var sweepBounds = new MacRect(0f, 0f, 120f, 120f);
                    vector.SaveLayer(opacity: 0.45f, blendMode: MacBlendMode.Screen, bounds: sweepBounds);
                    try
                    {
                        float sweepX = (float)((elapsedSeconds * 65.0) % 180.0) - 30f;
                        // 先斜切再平移：Multiply(left, right) 遵循标准 SVG/CSS 仿射矩阵乘法顺序
                        MacMatrix2D sweepMatrix = MacMatrix2D.Multiply(
                            MacMatrix2D.CreateTranslation(sweepX, 0f),
                            MacMatrix2D.CreateSkewX(-18f));

                        vector.ConcatMatrix(sweepMatrix);
                        canvas.DrawPath(
                            GlowBar,
                            fill: MacLinearGradientBrush.Horizontal(
                                MacColor.FromRgba(255, 255, 255, 0.0),
                                MacColor.FromRgba(190, 235, 255, 0.85)));
                    }
                    finally
                    {
                        canvas.Restore(); // 与 vector.SaveLayer 配对
                    }
                }
                finally
                {
                    canvas.Restore(); // 与 ClipPath 作用域配对
                }
            }
            else
            {
                // 降级路径：在未实现 IMacVectorCanvas 的画布上仍可稳定绘制基础轮廓
                canvas.DrawPath(WaveTrack, fill: null, stroke: MacColor.FromRgb(56, 189, 248), strokeWidth: 3f, roundCap: true);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }
}
```

使用 `IMacVectorCanvas` 时请注意三个细节：
1. **`SaveLayer` 必须与 `canvas.Restore()` 成对出现**：即使使用了 `vector.SaveLayer(opacity, blendMode, bounds)`，出栈依然调用 `canvas.Restore()`，并用 `try / finally` 防止异常导致状态栈失衡。
2. **尽量传入精确的 `bounds` 提示**：为 `SaveLayer` 指定紧贴绘制范围的 `bounds`，可以显著缩小离屏纹理的像素面积并降低 GPU/CPU 带宽消耗。
3. **透明离屏层的子像素抗锯齿保护**：在 `SkiaMacCanvas` 上开启混合模式或半透明离屏层期间，底层渲染API会自动抑制 ClearType LCD 子像素渲染以避免透明边缘彩边，并在 `Restore()` 后自动恢复。

---

## 5. 复用不可变 `MacVectorPath` 实现零每帧原生分配

`MacVectorPath` 是跨后端的托管矢量路径构建器，内部维护一个单调递增的 **`Version`** 计数器：每当调用 `MoveTo`、`LineTo`、`QuadTo`、`CubicTo`、`Close`、更改 `FillRule`（值实际变化时）或对非空路径调用 `Clear()` 时，`Version` 都会自动加一。

`SkiaMacCanvas` 内部通过 `ConditionalWeakTable<MacVectorPath, CachedSkPath>` 将托管 `MacVectorPath` 实例映射到已编译的原生 `SKPath` 快照（连同惰性计算的 `TightBounds`），并以 `MacVectorPath.Version` 作为缓存校验键：

- 当同一个 `MacVectorPath` 实例在多帧之间保持 `Version` 不变时，`SkiaMacCanvas` 直接无锁命中已编译快照，**实现每帧零 `SKPath` 原生对象分配与零命令重解析**；
- 当 `MacVectorPath` 不再被托管代码引用而被 GC 回收时，弱引用表中的原生 `SKPath` 快照也会随之安全释放，不会发生原生内存泄漏。

### 5.1 反模式 vs 推荐模式

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;

// ❌ 反模式：在 OnRender 中每帧新建或 Clear()+重建 MacVectorPath
// 每次新建实例都会错失 ConditionalWeakTable 缓存；每帧 Clear()+重加点会不断递增 Version，
// 迫使渲染API每帧重新编译并分配新的原生 SKPath。
public sealed class SlowSpinner : MacElement
{
    public float Angle { get; set; }

    protected override void OnRender(IMacCanvas canvas)
    {
        var path = new MacVectorPath(); // 每帧分配新托管对象并触发原生 SKPath 重新编译！
        path.MoveTo(Bounds.CenterX, Bounds.Y + 4f)
            .LineTo(Bounds.Right - 4f, Bounds.CenterY)
            .LineTo(Bounds.CenterX, Bounds.Bottom - 4f)
            .LineTo(Bounds.X + 4f, Bounds.CenterY)
            .Close();

        canvas.Save();
        try
        {
            canvas.Rotate(Angle, Bounds.CenterX, Bounds.CenterY);
            canvas.DrawPath(path, new MacSolidBrush(EffectiveTheme.AccentColor));
        }
        finally
        {
            canvas.Restore();
        }
    }
}

// ✅ 推荐模式：跨帧复用不可变 MacVectorPath，动效交给画布变换或仅在尺寸变化时按需重建
public sealed class ZeroAllocVectorBadge : MacElement
{
    // 1. 静态不变图形：使用归一化坐标在静态构造期只构建一次，全生命周期 Version 恒定
    private static readonly MacVectorPath DonutBadge = BuildNormalizedDonut();

    // 2. 依赖控件尺寸的图形：仅在 Bounds.Size 实际变化时重新生成并替换实例
    private MacVectorPath? _cachedOutlinePath;
    private MacSize _cachedOutlineSize;

    private static MacVectorPath BuildNormalizedDonut()
    {
        var path = new MacVectorPath { FillRule = MacPathFillRule.EvenOdd };
        // 外环与内孔同向绕行，配合 EvenOdd 规则自然镂空中心
        path.MoveTo(-10f, -10f).LineTo(10f, -10f).LineTo(10f, 10f).LineTo(-10f, 10f).Close();
        path.MoveTo(-5f, -5f).LineTo(5f, -5f).LineTo(5f, 5f).LineTo(-5f, 5f).Close();
        return path;
    }

    private MacVectorPath GetOrBuildOutlinePath(MacSize size)
    {
        if (_cachedOutlinePath is not null && _cachedOutlineSize == size)
            return _cachedOutlinePath;

        float w = size.Width;
        float h = size.Height;
        float cut = Math.Min(w, h) * 0.18f;

        // 构建新实例后保持不可变，供后续所有帧直接命中 Version 缓存
        _cachedOutlinePath = new MacVectorPath()
            .MoveTo(cut, 0f)
            .LineTo(w, 0f)
            .LineTo(w, h - cut)
            .LineTo(w - cut, h)
            .LineTo(0f, h)
            .LineTo(0f, cut)
            .Close();
        _cachedOutlineSize = size;
        return _cachedOutlinePath;
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty) return;

        MacVectorPath outline = GetOrBuildOutlinePath(Bounds.Size);
        canvas.Save();
        try
        {
            canvas.Translate(Bounds.X, Bounds.Y);
            canvas.DrawPath(outline, new MacSolidBrush(EffectiveTheme.CardBackground), EffectiveTheme.BorderMid, 1f);

            // 复用静态 DonutBadge：只平移/缩放画布矩阵，路径 Version 永不变更
            canvas.Translate(Bounds.Width * 0.5f, Bounds.Height * 0.5f);
            float iconScale = Math.Min(Bounds.Width, Bounds.Height) / 36f;
            canvas.Scale(iconScale, iconScale);
            canvas.DrawPath(DonutBadge, new MacSolidBrush(EffectiveTheme.AccentColor));
        }
        finally
        {
            canvas.Restore();
        }
    }
}
```

> **性能要点**：对于旋转、缩放、脉冲、虚线流动等高频 60–240 FPS 动画，请把几何定义固定在不可变 `MacVectorPath` 中，把变化量放到 `canvas.Translate`/`Scale`/`Rotate`、`vector.ConcatMatrix(MacMatrix2D)` 或 `MacStrokeStyle.DashPhase` 上。只有当拓扑结构或数据点本身变化时才更新或重建路径。

---

## 6. 在自定义控件中规范使用 `MacTextStyle` 高级排版

`MacTextStyle` 是不可变 `record`。在自定义控件中，最干净的做法是先从 `EffectiveTheme.Typography.GetStyle(role, color, alignment)` 获取遵循 Apple HIG 的字阶基准样式，再用 C# `with` 表达式按需叠加 0.6 系列排版扩展属性：

| 属性 | 类型 | 默认值 | 说明与典型用法 |
| :--- | :--- | :--- | :--- |
| `Slant` | `MacFontSlant` | `Upright` | 字体倾斜姿态：`Upright`（直立）、`Italic`（优先真斜体，缺失时自动合成倾斜）、`Oblique`（倾斜） |
| `Decorations` | `MacTextDecorations`（`[Flags]`） | `None` | 文本装饰线：`Underline`、`Strikethrough`、`Overline`，支持按位组合（如 `Underline \| Strikethrough`） |
| `DecorationColor` | `MacColor?` | `null` | 装饰线独立配色；为 `null` 时自动跟随文本主色 `Color` |
| `FlowDirection` | `MacFlowDirection` | `Auto` | Unicode 双向排版（UAX #9）基准方向：`Auto`（按首个强方向字符自动识别）、`LeftToRight`、`RightToLeft` |
| `OpenTypeFeatures` | `string?` | `null` | OpenType 特性标签（支持逗号/分号/空格分隔，如 `"tnum"`、`"tnum,zero"`、`"liga,calt"`、`"-liga,+smcp"`、`"ss01=2"`）；设置后自动经由 HarfBuzz 塑形，零正则且 NativeAOT 安全 |

### 6.1 实战：保持测量与绘制一致的自定义指标卡片控件

设计自定义文本控件时，务必遵守两条原则：
1. **测量与绘制共用同一份 `MacTextStyle` 解析方法**（在 `MeasureOverride` 中调用 `MacTextMetrics.Measure(text, style, maxWidth)`，在 `OnRender` 中调用 `canvas.DrawText(text, rect, style)`），避免字体倾斜、OpenType 特性或双向重排导致截断错位。
2. **精确区分脏标记**：修改会影响文本宽高的属性（`Text`、`Slant`、`FlowDirection`、`OpenTypeFeatures`、`FontSize`）时调用 `InvalidateMeasure()` + `InvalidateVisual()`；仅修改颜色或装饰线（`Decorations`、`DecorationColor`）时只需调用 `InvalidateVisual()`。

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Core;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MyApp.Controls;

public sealed class MacPriceMetricBadge : MacElement
{
    private string _currentPrice = "$129.00";
    private string _originalPrice = "$169.00";
    private string _caption = "Limited offer";
    private MacFlowDirection _flowDirection = MacFlowDirection.Auto;

    public string CurrentPrice
    {
        get => _currentPrice;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_currentPrice, next, StringComparison.Ordinal)) return;
            _currentPrice = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string OriginalPrice
    {
        get => _originalPrice;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_originalPrice, next, StringComparison.Ordinal)) return;
            _originalPrice = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string Caption
    {
        get => _caption;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_caption, next, StringComparison.Ordinal)) return;
            _caption = next;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public MacFlowDirection FlowDirection
    {
        get => _flowDirection;
        set
        {
            if (_flowDirection == value) return;
            _flowDirection = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    private MacTextStyle ResolveCurrentPriceStyle(MacTheme theme) =>
        theme.Typography.GetStyle(MacTypographyRole.Title2, ApplyElementOpacity(theme.LabelColor)) with
        {
            Weight = MacFontWeight.SemiBold,
            FlowDirection = _flowDirection,
            // 等宽数字（tnum）+ 带斜杠零（zero），防止实时价格刷新时横向抖动
            OpenTypeFeatures = "tnum,zero"
        };

    private MacTextStyle ResolveOriginalPriceStyle(MacTheme theme) =>
        theme.Typography.GetStyle(MacTypographyRole.Callout, ApplyElementOpacity(theme.SecondaryLabelColor)) with
        {
            Decorations = MacTextDecorations.Strikethrough,
            DecorationColor = ApplyElementOpacity(theme.DestructiveColor.WithOpacity(0.75)),
            FlowDirection = _flowDirection,
            OpenTypeFeatures = "tnum"
        };

    private MacTextStyle ResolveCaptionStyle(MacTheme theme) =>
        theme.Typography.GetStyle(MacTypographyRole.Caption1, ApplyElementOpacity(theme.AccentColor)) with
        {
            Slant = MacFontSlant.Italic,
            Decorations = MacTextDecorations.Underline,
            FlowDirection = _flowDirection
        };

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        MacTheme theme = EffectiveTheme;
        MacSize currentSize = MacTextMetrics.Measure(_currentPrice, ResolveCurrentPriceStyle(theme));
        MacSize originalSize = MacTextMetrics.Measure(_originalPrice, ResolveOriginalPriceStyle(theme));
        MacSize captionSize = MacTextMetrics.Measure(_caption, ResolveCaptionStyle(theme));

        float topRowWidth = currentSize.Width + 8f + originalSize.Width;
        float width = Math.Max(topRowWidth, captionSize.Width) + 24f;
        float height = Math.Max(currentSize.Height, originalSize.Height) + captionSize.Height + 18f;

        return new MacSize(
            Math.Min(width, availableSize.Width),
            Math.Min(height, availableSize.Height));
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty) return;

        MacTheme theme = EffectiveTheme;
        MacTextStyle currentStyle = ResolveCurrentPriceStyle(theme);
        MacTextStyle originalStyle = ResolveOriginalPriceStyle(theme);
        MacTextStyle captionStyle = ResolveCaptionStyle(theme);

        canvas.DrawRoundRect(
            Bounds,
            new MacCornerRadius(12f),
            new MacSolidBrush(theme.CardBackground),
            theme.BorderLow,
            strokeWidth: 1f,
            squircle: true);

        MacSize currentSize = MacTextMetrics.Measure(_currentPrice, currentStyle);
        float innerX = Bounds.X + 12f;
        float topY = Bounds.Y + 8f;
        float topRowHeight = Math.Max(currentSize.Height, 22f);

        canvas.DrawText(_currentPrice, new MacRect(innerX, topY, currentSize.Width + 2f, topRowHeight), currentStyle);
        canvas.DrawText(
            _originalPrice,
            new MacRect(innerX + currentSize.Width + 8f, topY, Math.Max(0f, Bounds.Width - currentSize.Width - 32f), topRowHeight),
            originalStyle);

        canvas.DrawText(
            _caption,
            new MacRect(innerX, topY + topRowHeight + 2f, Math.Max(0f, Bounds.Width - 24f), Math.Max(0f, Bounds.Height - topRowHeight - 18f)),
            captionStyle);
    }
}
```

---

## 7. 使用 `RecordingCanvas` 编写无头单元测试

MacUI.Sharp 内置的 `RecordingCanvas` 同时实现了 `IMacCanvas` 与 `IMacVectorCanvas`，会完整记录所有绘制、矢量裁剪、描边样式、仿射矩阵、混合模式离屏层与排版属性，并实时跟踪 `SaveDepth`。编写控件测试时无需任何窗口系统或 GPU：

```csharp
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

public class MacPillBadgeButtonTests
{
    [Fact]
    public void LiquidGlassMode_EmitsBackdropBlur_AndBalancesSaveRestore()
    {
        var button = new MacPillBadgeButton
        {
            Text = "通知",
            BadgeCount = 5,
            LocalTheme = MacTheme.Create(MacThemeMode.Dark, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
        };

        button.Measure(new MacSize(300, 100));
        button.Arrange(new MacRect(0, 0, 140, 32));

        var canvas = new RecordingCanvas();
        button.Render(canvas);

        Assert.Equal(0, canvas.SaveDepth);
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.True(canvas.HasCommand("DrawText"));
    }

    [Fact]
    public void ClickInsideBounds_FiresClickedEvent()
    {
        var button = new MacPillBadgeButton { Text = "发送" };
        button.Arrange(new MacRect(10, 10, 120, 32));

        int clicks = 0;
        button.Clicked += () => clicks++;

        var pos = new MacPoint(40, 26);
        button.OnPointerPressed(new MacPointerEventArgs(pos, MacPointerButton.Left));
        button.OnPointerReleased(new MacPointerEventArgs(pos, MacPointerButton.Left));

        Assert.Equal(1, clicks);
    }
}
```

### 7.1 断言 `MacDrawingSurface`、`IMacVectorCanvas` 与 `MacTextStyle`

针对 0.6 系列的矢量绘制与高级排版控件，可以直接断言 `RecordingCanvas` 的强类型集合（`ClippedPaths`、`StyledPathDraws`、`ConcatenatedMatrices`、`BlendLayers`）与 `DrawText` 详情：

```csharp
using MacUI.Sharp.Controls;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using Xunit;

public class VectorAndTypographyControlTests
{
    [Fact]
    public void DrawingSurface_RecordsVectorClipStrokeMatrixAndBlendLayer()
    {
        var surface = new MacDrawingSurface(
            onAnimatedDraw: (canvas, bounds, elapsed) => VectorGaugePainter.Render(canvas, bounds, elapsed),
            isAnimating: false)
        {
            CornerRadius = new MacCornerRadius(12f)
        };

        surface.Arrange(new MacRect(0f, 0f, 160f, 160f));
        surface.StepAnimation(0.25); // 确定性推进动画时间，不依赖系统时钟

        var canvas = new RecordingCanvas();
        surface.Render(canvas);

        Assert.Equal(0, canvas.SaveDepth);
        Assert.Equal(1, canvas.ClipPathCount);
        Assert.Equal(1, canvas.StyledPathDrawCount);
        Assert.Equal(1, canvas.ConcatMatrixCount);
        Assert.Equal(1, canvas.BlendLayerCount);

        RecordedStyledPath styledDraw = canvas.StyledPathDraws[0];
        Assert.NotNull(styledDraw.StrokeStyle);
        Assert.Equal(MacStrokeCap.Round, styledDraw.StrokeStyle!.Cap);
        Assert.IsType<MacLinearGradientBrush>(styledDraw.StrokeStyle.Brush);

        RecordedBlendLayer blendLayer = canvas.BlendLayers[0];
        Assert.Equal(MacBlendMode.Screen, blendLayer.BlendMode);
    }

    [Fact]
    public void PriceMetricBadge_EmitsSlantDecorationsFlowDirectionAndOpenTypeFeatures()
    {
        var badge = new MacPriceMetricBadge
        {
            CurrentPrice = "$129.00",
            OriginalPrice = "$169.00",
            Caption = "عرض خاص",
            FlowDirection = MacFlowDirection.RightToLeft
        };

        badge.Measure(new MacSize(320f, 120f));
        badge.Arrange(new MacRect(0f, 0f, 220f, 64f));

        var canvas = new RecordingCanvas();
        badge.Render(canvas);

        Assert.Equal(0, canvas.SaveDepth);
        var textRecords = canvas.GetRecords("DrawText");
        Assert.Contains(textRecords, r => r.Detail is not null && r.Detail.Contains("openTypeFeatures=tnum,zero") && r.Detail.Contains("flowDirection=RightToLeft"));
        Assert.Contains(textRecords, r => r.Detail is not null && r.Detail.Contains("decorations=Strikethrough"));
        Assert.Contains(textRecords, r => r.Detail is not null && r.Detail.Contains("slant=Italic"));
    }
}
```

---

## 8. 自定义控件最佳实践清单

- [ ] **禁止直接依赖 `SkiaSharp`**：保持控件只依赖 `IMacCanvas` / `IMacVectorCanvas` 与 `MacUI.Sharp.*` 核心命名空间。
- [ ] **矢量高级能力优雅降级**：通过 `if (canvas is IMacVectorCanvas vector)` 检测矢量能力，为裁剪、虚线渐变描边、仿射矩阵与混合模式提供清晰结构。
- [ ] **跨帧复用不可变 `MacVectorPath`**：静态路径预构建为 `static readonly`，尺寸相关路径仅在 `Bounds.Size` 改变时重建，让 `SkiaMacCanvas` 凭借 `Version` 缓存实现零每帧原生 `SKPath` 分配。
- [ ] **确保 `Save` / `SaveLayer` 与 `Restore` 严格配对**：均使用 `try / finally` 保护，并在单元测试中断言 `Assert.Equal(0, canvas.SaveDepth)`。
- [ ] **配合 `RenderOnDemand` 管理动画生命周期**：继承 `MacElement` 时正确覆写 `HasActiveAnimation`；使用 `MacDrawingSurface` 时在动效结束后关闭 `IsAnimating`，以便回到零功耗休眠。
- [ ] **规范使用 `MacTextStyle` 与 `MacTextMetrics`**：从 `EffectiveTheme.Typography.GetStyle(...)` 派生样式，让 `MeasureOverride` 与 `OnRender` 共享同一份 `MacTextStyle`；实时数值启用 `OpenTypeFeatures = "tnum"`，多语言文本透传 `FlowDirection`，默认提示词优先读取 `MacLocalization.Current`。
- [ ] **支持 `.NET 4.8` 兼容语法**：涉及数学钳制时使用 `MathHelper.Clamp` 而非 `Math.Clamp`，避免直接调用 `.NET 4.8` 缺失的现代 BCL 重载。
- [ ] **处理 `IsEnabled == false` 视觉态**：禁用时降低不透明度并忽略指针与键盘触发。
- [ ] **兼顾 Classic 与 Liquid Glass**：在 `theme.IsLiquidGlass` 为真时启用背景毛玻璃与高光描边，为假时回退到精致经典渐变材质。

---

## 延伸阅读

- [核心架构与渲染API](./architecture.md)
- [性能模式、帧率解锁与渲染优化](../usage/performance-and-frame-rate.md)
- [主题、液态玻璃与多语言](../usage/theming-and-liquid-glass.md)
