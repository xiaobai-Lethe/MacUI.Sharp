using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Skia;

/// <summary>
/// Optional SkSL <see cref="SKRuntimeEffect"/> shader generating an Apple macOS 26 Tahoe
/// Liquid Glass optical refraction rim for rounded glass surfaces.
/// </summary>
/// <remarks>
/// The SkSL program is compiled lazily once on first use and gracefully degrades
/// (<see cref="IsAvailable"/> becomes <see langword="false"/> and <see cref="CompileError"/>
/// captures diagnostics) if the active runtime or Skia backend lacks SkSL support.
/// The shader outputs strictly premultiplied RGBA whose alpha fades smoothly to <c>0</c>
/// both outside the rounded rectangle and across its interior, preserving crisp text readability.
/// </remarks>
public static class SkiaLiquidGlassShader
{
    private const float MinStrengthThreshold = 0.001f;
    private const float MaxStrengthClamp = 2.5f;
    private const float MinBoundsExtent = 4f;
    private const float InvByte = 1f / 255f;

    /// <summary>
    /// Deterministic SkiaSharp 3.x SkSL source for the Liquid Glass inner optical refraction rim.
    /// </summary>
    private const string RefractionRimSksl = """
        uniform float4 uBounds;
        uniform float uCornerRadius;
        uniform float uStrength;
        uniform float uIsDark;
        uniform float4 uAccent;

        half4 main(float2 fragCoord) {
            float2 size = uBounds.zw;
            float2 halfSize = size * 0.5;
            float2 center = uBounds.xy + halfSize;
            float2 p = fragCoord - center;

            float minHalf = min(halfSize.x, halfSize.y);
            float r = clamp(uCornerRadius, 0.0, minHalf);
            float2 b = max(halfSize - float2(r), float2(0.0));

            // Exact signed distance field (SDF) of the rounded rectangle:
            // sdf < 0 inside, sdf == 0 on the perimeter, sdf > 0 outside.
            float2 q = abs(p) - b;
            float2 qPos = max(q, float2(0.0));
            float outerDist = length(qPos);
            float innerDist = min(max(q.x, q.y), 0.0);
            float sdf = outerDist + innerDist - r;

            // Positive logical distance inward from the perimeter.
            float distFromEdge = -sdf;

            // Thin inner optical bevel band (~2.5-5.8 logical px, capped on compact pills so the center stays clear).
            float bandWidth = clamp(2.5 + r * 0.14, 2.5, 5.8);
            bandWidth = min(bandWidth, max(minHalf * 0.42, 1.5));

            if (distFromEdge <= 0.0 || distFromEdge >= bandWidth) {
                return half4(0.0);
            }

            // Analytical outward unit normal (nx, ny) derived from the rounded-rect SDF gradient.
            float2 s = float2(p.x < 0.0 ? -1.0 : 1.0, p.y < 0.0 ? -1.0 : 1.0);
            float2 gradAbs;
            if (q.x > 0.0 && q.y > 0.0) {
                gradAbs = q / max(outerDist, 0.0001);
            } else {
                float edgeMix = smoothstep(-0.75, 0.75, q.x - q.y);
                float2 straightGrad = float2(edgeMix, 1.0 - edgeMix);
                gradAbs = straightGrad / max(length(straightGrad), 0.0001);
            }
            float2 normal = s * gradAbs;

            // Smooth outer anti-aliasing right inside the perimeter and zero-alpha inner fade.
            float t = clamp(distFromEdge / bandWidth, 0.0, 1.0);
            float outerAA = smoothstep(0.0, 0.75, distFromEdge);
            float innerFade = 1.0 - smoothstep(0.0, 1.0, t);
            float rimBody = innerFade * innerFade;
            float rimSharp = rimBody * innerFade;

            // Directional Apple Liquid Glass lighting:
            // top-left studio key specular + opposite bottom-right internal refraction bounce.
            float2 keyDir = float2(-0.5547, -0.8321);
            float2 bounceDir = float2(0.6178, 0.7863);
            float keyDot = max(dot(normal, keyDir), 0.0);
            float bounceDot = max(dot(normal, bounceDir), 0.0);

            float keySpec = keyDot * 0.50 + keyDot * keyDot * 0.50;
            float bounceSpec = bounceDot * 0.24 + bounceDot * bounceDot * 0.56;

            // Subtle chromatic dispersion (R/B phase offset along the oblique grazing shoulders).
            float tangent = clamp(normal.x * keyDir.y - normal.y * keyDir.x, -1.0, 1.0);
            float grazing = tangent * abs(tangent);
            float prismEnvelope = 4.0 * t * (1.0 - t);
            float dispPhase = grazing * prismEnvelope;
            float tR = clamp(t - 0.10 * dispPhase, 0.0, 1.0);
            float tB = clamp(t + 0.10 * dispPhase, 0.0, 1.0);
            float fadeR = 1.0 - smoothstep(0.0, 1.0, tR);
            float fadeB = 1.0 - smoothstep(0.0, 1.0, tB);
            float3 chromaticBias = float3(
                (fadeR * fadeR - rimBody) * 0.55 + 0.15 * dispPhase,
                -0.015 * abs(dispPhase),
                (fadeB * fadeB - rimBody) * 0.55 - 0.15 * dispPhase
            );

            float isDark = clamp(uIsDark, 0.0, 1.0);
            float accentAmount = clamp(uAccent.a, 0.0, 1.0);
            float3 accentRgb = clamp(uAccent.rgb, float3(0.0), float3(1.0));

            float3 keyColor = mix(float3(1.0, 1.0, 1.0), float3(0.95, 0.98, 1.0), isDark);
            float3 neutralBounce = mix(float3(0.86, 0.92, 0.99), float3(0.76, 0.86, 0.98), isDark);
            float3 bounceColor = mix(neutralBounce, accentRgb, accentAmount * mix(0.26, 0.38, isDark));

            float keyEnergy = keySpec * (0.58 * rimSharp + 0.42 * rimBody);
            float bounceEnergy = bounceSpec * (0.35 * rimSharp + 0.65 * rimBody);
            float ambientEnergy = 0.15 * rimBody;

            float totalEnergy = keyEnergy + bounceEnergy * mix(0.55, 0.68, isDark) + ambientEnergy;
            float weightSum = max(keyEnergy + bounceEnergy + ambientEnergy, 0.0001);
            float3 baseRgb = (
                keyColor * keyEnergy +
                bounceColor * bounceEnergy +
                mix(keyColor, bounceColor, 0.45) * ambientEnergy
            ) / weightSum;

            float3 rgb = clamp(baseRgb + chromaticBias * mix(0.70, 0.90, isDark), float3(0.0), float3(1.0));
            float strength = clamp(uStrength, 0.0, 2.5);
            float baseOpacity = mix(0.54, 0.44, isDark);
            float alpha = clamp(outerAA * totalEnergy * baseOpacity * strength, 0.0, 1.0);

            // Crisp specular crest highlight near the outer bevel shoulder.
            float crest = outerAA * rimSharp * (0.16 * keySpec + 0.06 * bounceSpec) * strength;
            alpha = clamp(alpha + crest * mix(0.55, 0.45, isDark), 0.0, 1.0);

            return half4(half3(rgb * alpha), half(alpha));
        }
        """;

    private static readonly Lazy<CompiledEffectState> CompiledEffect = new(
        CompileEffectOnce,
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Gets a value indicating whether the SkSL Liquid Glass refraction rim <see cref="SKRuntimeEffect"/>
    /// compiled successfully and is available on the active runtime.
    /// </summary>
    public static bool IsAvailable => CompiledEffect.Value.Effect is not null;

    /// <summary>
    /// Gets the diagnostic error message captured if SkSL shader compilation failed,
    /// or <see langword="null"/> when <see cref="IsAvailable"/> is <see langword="true"/>.
    /// </summary>
    public static string? CompileError => CompiledEffect.Value.CompileError;

    /// <summary>
    /// Creates a caller-owned <see cref="SKShader"/> rendering a directional Liquid Glass optical
    /// refraction rim inside the rounded rectangle defined by <paramref name="bounds"/> and
    /// <paramref name="cornerRadius"/>.
    /// </summary>
    /// <param name="bounds">Logical bounding rectangle of the glass surface in local canvas coordinates; all coordinates must be finite and width and height must exceed <c>4</c> DIPs.</param>
    /// <param name="cornerRadius">Uniform logical corner radius of the glass surface (<see cref="float.NaN"/> is treated as <c>0</c>; finite values are clamped to <c>[0, min(width, height) / 2]</c>).</param>
    /// <param name="strength">Optical rim intensity multiplier; non-finite values or values &lt;= <c>0.001</c> return <see langword="null"/>, and positive values are clamped to <c>2.5</c>.</param>
    /// <param name="isDark"><see langword="true"/> for dark-mode glass calibration; <see langword="false"/> for light mode.</param>
    /// <param name="accentHint">Optional accent tint color blended subtly into the bottom-right internal refraction bounce.</param>
    /// <returns>
    /// A newly allocated, caller-owned <see cref="SKShader"/>, or <see langword="null"/> if SkSL is unavailable,
    /// <paramref name="strength"/> is non-finite or &lt;= <c>0.001</c>, or <paramref name="bounds"/> is non-finite
    /// or has width or height &lt;= <c>4</c>.
    /// </returns>
    public static SKShader? TryCreateRefractionRimShader(
        SKRect bounds,
        float cornerRadius,
        float strength,
        bool isDark,
        MacColor accentHint)
    {
        SKRuntimeEffect? effect = CompiledEffect.Value.Effect;
        if (effect is null)
        {
            return null;
        }

        if (!(strength > MinStrengthThreshold) || float.IsInfinity(strength))
        {
            return null;
        }

        if (float.IsNaN(bounds.Left) ||
            float.IsNaN(bounds.Top) ||
            float.IsNaN(bounds.Width) ||
            float.IsNaN(bounds.Height) ||
            float.IsInfinity(bounds.Left) ||
            float.IsInfinity(bounds.Top) ||
            float.IsInfinity(bounds.Width) ||
            float.IsInfinity(bounds.Height) ||
            bounds.Width <= MinBoundsExtent ||
            bounds.Height <= MinBoundsExtent)
        {
            return null;
        }

        float maxRadius = Math.Min(bounds.Width, bounds.Height) * 0.5f;
        float clampedRadius = float.IsNaN(cornerRadius)
            ? 0f
            : MathHelper.Clamp(cornerRadius, 0f, maxRadius);
        float clampedStrength = MathHelper.Clamp(strength, 0f, MaxStrengthClamp);

        try
        {
            using var uniforms = new SKRuntimeEffectUniforms(effect);

            ReadOnlySpan<float> boundsVec = stackalloc float[4]
            {
                bounds.Left,
                bounds.Top,
                bounds.Width,
                bounds.Height
            };
            ReadOnlySpan<float> accentVec = stackalloc float[4]
            {
                accentHint.R * InvByte,
                accentHint.G * InvByte,
                accentHint.B * InvByte,
                accentHint.A * InvByte
            };

            uniforms["uBounds"] = boundsVec;
            uniforms["uCornerRadius"] = clampedRadius;
            uniforms["uStrength"] = clampedStrength;
            uniforms["uIsDark"] = isDark ? 1f : 0f;
            uniforms["uAccent"] = accentVec;

            return effect.ToShader(uniforms);
        }
        catch
        {
            return null;
        }
    }

    private static CompiledEffectState CompileEffectOnce()
    {
        try
        {
            SKRuntimeEffect? effect = SKRuntimeEffect.CreateShader(RefractionRimSksl, out string errors);
            if (effect is not null)
            {
                return new CompiledEffectState(effect, compileError: null);
            }

            string message = string.IsNullOrWhiteSpace(errors)
                ? "SKRuntimeEffect.CreateShader returned null without diagnostic details."
                : errors.Trim();
            return new CompiledEffectState(effect: null, compileError: message);
        }
        catch (Exception ex)
        {
            return new CompiledEffectState(effect: null, compileError: ex.Message);
        }
    }

    private sealed class CompiledEffectState
    {
        public CompiledEffectState(SKRuntimeEffect? effect, string? compileError)
        {
            Effect = effect;
            CompileError = compileError;
        }

        public SKRuntimeEffect? Effect { get; }

        public string? CompileError { get; }
    }
}
