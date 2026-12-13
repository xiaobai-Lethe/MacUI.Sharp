# 自定义苹果风格控件开发指南

本指南将一步步演示如何在 **MacUI.Sharp** 中开发一个具备真实苹果视觉质感（连续曲率 Squircle、Liquid Glass 毛玻璃、顶部高光边、弹簧物理动画、完整键鼠与焦点交互）的自定义控件，并结合 `RecordingCanvas` 编写 100% 无头、确定性的单元测试。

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

## 3. 使用 `RecordingCanvas` 编写无头单元测试

MacUI.Sharp 内置的 `RecordingCanvas` 会完整记录所有 `IMacCanvas` 调用并跟踪 `SaveDepth`。编写控件测试时无需任何窗口系统或 GPU：

```csharp
using MacUI.Sharp.Abstractions;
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

---

## 4. 自定义控件最佳实践清单

- [ ] **禁止直接依赖 `SkiaSharp`**：保持控件只依赖 `IMacCanvas` 与 `MacUI.Sharp.*` 核心命名空间。
- [ ] **确保 `Save` / `Restore` 配对**：在单元测试中断言 `Assert.Equal(0, canvas.SaveDepth)`。
- [ ] **配合 `RenderOnDemand` 覆写 `HasActiveAnimation`**：控件存在进行中的弹簧或缓动动画时返回 `true`，收敛后返回 `false` 以进入零功耗休眠。
- [ ] **使用 `MacTextMetrics` 与 `MacLocalization.Current`**：精确文本测量借助 `MacTextMetrics`（自动对接 `SkiaTextMeasurer`），内置默认提示词优先从 `MacLocalization.Current` 读取。
- [ ] **支持 `.NET 4.8` 兼容语法**：涉及数学钳制时使用 `MathHelper.Clamp` 而非 `Math.Clamp`。
- [ ] **处理 `IsEnabled == false` 视觉态**：禁用时降低不透明度并忽略指针与键盘触发。
- [ ] **兼顾 Classic 与 Liquid Glass**：在 `theme.IsLiquidGlass` 为真时启用背景毛玻璃与高光描边，为假时回退到精致经典渐变材质。
