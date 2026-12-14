using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;

namespace MacUI.Sharp.Core;

/// <summary>
/// Zero-allocation snapshot of real-time frame rendering, dirty-rect partial repaint,
/// animation wakeup, culling, and GPU cache metrics captured by <see cref="Controls.MacWindowRoot"/>.
/// </summary>
public readonly struct MacFrameTelemetry
{
    public MacFrameTelemetry(
        float fps,
        double lastFrameCpuMs,
        double averageFrameCpuMs,
        bool lastFrameWasPartialRepaint,
        float partialRepaintRatio,
        float lastDirtyAreaPercent,
        int activeAnimationCount,
        int scheduledWakeCount,
        double? nextWakeDelaySeconds,
        int culledElementCount,
        long gpuResourceCacheBytes,
        MacPerformanceMode performanceMode,
        MacFrameRateLimitMode frameRateMode,
        int targetFps,
        string activeBackend,
        bool retainedGpuLayerActive)
    {
        Fps = fps;
        LastFrameCpuMs = lastFrameCpuMs;
        AverageFrameCpuMs = averageFrameCpuMs;
        LastFrameWasPartialRepaint = lastFrameWasPartialRepaint;
        PartialRepaintRatio = partialRepaintRatio;
        LastDirtyAreaPercent = lastDirtyAreaPercent;
        ActiveAnimationCount = activeAnimationCount;
        ScheduledWakeCount = scheduledWakeCount;
        NextWakeDelaySeconds = nextWakeDelaySeconds;
        CulledElementCount = culledElementCount;
        GpuResourceCacheBytes = gpuResourceCacheBytes;
        PerformanceMode = performanceMode;
        FrameRateMode = frameRateMode;
        TargetFps = targetFps;
        ActiveBackend = activeBackend ?? string.Empty;
        RetainedGpuLayerActive = retainedGpuLayerActive;
    }

    /// <summary>Smoothed effective frames per second during active rendering (0 when completely idle).</summary>
    public float Fps { get; }

    /// <summary>CPU time spent rendering the most recent frame in milliseconds.</summary>
    public double LastFrameCpuMs { get; }

    /// <summary>Exponential moving average CPU frame time in milliseconds.</summary>
    public double AverageFrameCpuMs { get; }

    /// <summary>Indicates whether the last frame used dirty-rect partial repaint clipping.</summary>
    public bool LastFrameWasPartialRepaint { get; }

    /// <summary>Fraction (0..1) of recent frames that completed via partial dirty-rect repaint.</summary>
    public float PartialRepaintRatio { get; }

    /// <summary>Percentage (0..100) of the window area rasterized in the most recent frame.</summary>
    public float LastDirtyAreaPercent { get; }

    /// <summary>Number of visible elements requesting continuous full-rate animation frames.</summary>
    public int ActiveAnimationCount { get; }

    /// <summary>Number of visible elements using event-driven timed wakeups (carets, spinners, toasts).</summary>
    public int ScheduledWakeCount { get; }

    /// <summary>Delay in seconds until the next scheduled animation wake, 0 for immediate, or null if idle.</summary>
    public double? NextWakeDelaySeconds { get; }

    /// <summary>Number of visual elements skipped during the last render pass by dirty-rect / viewport culling.</summary>
    public int CulledElementCount { get; }

    /// <summary>Current Skia GPU resource cache occupancy in bytes (0 on software backend).</summary>
    public long GpuResourceCacheBytes { get; }

    /// <summary>Currently active global performance profile.</summary>
    public MacPerformanceMode PerformanceMode { get; }

    /// <summary>Currently active animation frame-rate limit mode.</summary>
    public MacFrameRateLimitMode FrameRateMode { get; }

    /// <summary>Configured custom FPS cap (0 when auto-detecting display refresh).</summary>
    public int TargetFps { get; }

    /// <summary>Human-readable active render backend label.</summary>
    public string ActiveBackend { get; }

    /// <summary>Whether an Avalonia-style persistent GPU offscreen backing layer is active.</summary>
    public bool RetainedGpuLayerActive { get; }

    /// <summary>GPU resource cache usage formatted in megabytes.</summary>
    public double GpuResourceCacheMegabytes => GpuResourceCacheBytes / (1024.0 * 1024.0);
}

/// <summary>
/// Centralized policy table translating <see cref="MacPerformanceMode"/> and <see cref="MacFrameRateLimitMode"/>
/// into concrete GPU cache limits, backdrop blur downsampling scales, shadow strategies, idle purge delays,
/// and frame pacing intervals.
/// </summary>
public static class MacPerformancePolicy
{
    public const long HighQualityGpuCacheBytes = 96L * 1024L * 1024L;
    public const long BalancedGpuCacheBytes = 48L * 1024L * 1024L;
    public const long PowerSaverGpuCacheBytes = 24L * 1024L * 1024L;

    /// <summary>Minimum allowed explicit target FPS when <see cref="MacFrameRateLimitMode.FixedCap"/> is used.</summary>
    public const int MinExplicitFps = 15;

    /// <summary>Maximum allowed explicit target FPS when <see cref="MacFrameRateLimitMode.FixedCap"/> is used.</summary>
    public const int MaxExplicitFps = 10000;

    /// <summary>
    /// Gets the Skia <c>GRContext</c> resource cache byte budget for <paramref name="mode"/>.
    /// </summary>
    public static long GetGpuResourceCacheLimitBytes(MacPerformanceMode mode) => mode switch
    {
        MacPerformanceMode.HighQuality => HighQualityGpuCacheBytes,
        MacPerformanceMode.PowerSaver => PowerSaverGpuCacheBytes,
        _ => BalancedGpuCacheBytes
    };

    /// <summary>
    /// Gets how many seconds a window must remain completely idle before unlocked GPU scratch/texture
    /// resources are automatically purged to minimize background VRAM footprint.
    /// </summary>
    public static double GetIdlePurgeDelaySeconds(MacPerformanceMode mode) => mode switch
    {
        MacPerformanceMode.HighQuality => 10.0,
        MacPerformanceMode.PowerSaver => 2.0,
        _ => 5.0
    };

    /// <summary>
    /// Gets the frame interval in seconds used to pace low-frequency continuous indicators
    /// (such as indeterminate progress bars and shimmer skeletons).
    /// </summary>
    public static double GetLowFrequencyAnimationIntervalSeconds(MacPerformanceMode mode) => mode switch
    {
        MacPerformanceMode.HighQuality => 1.0 / 60.0,
        MacPerformanceMode.PowerSaver => 1.0 / 20.0,
        _ => 1.0 / 30.0
    };

    /// <summary>
    /// Gets the Liquid Glass backdrop blur downsampling factor:
    /// <c>1.0f</c> = full resolution, <c>0.5f</c> = half-resolution downsampled blur (~4x fewer fragment ops),
    /// <c>0.0f</c> = skip Gaussian backdrop blur and render lightweight frosted vibrancy tint.
    /// </summary>
    public static float GetBackdropBlurScale(MacPerformanceMode mode) => mode switch
    {
        MacPerformanceMode.HighQuality => 1.0f,
        MacPerformanceMode.PowerSaver => 0.0f,
        _ => 0.5f
    };

    /// <summary>
    /// Gets whether AntdUI-style cached shadow bitmaps should be preferred over live per-frame Gaussian shadow blurs.
    /// </summary>
    public static bool UseShadowBitmapCache(MacPerformanceMode mode) => mode == MacPerformanceMode.Balanced;

    /// <summary>
    /// Gets whether shadows should fall back to ultra-fast layered no-blur approximations (PowerSaver).
    /// </summary>
    public static bool UseFastNoBlurShadow(MacPerformanceMode mode) => mode == MacPerformanceMode.PowerSaver;

    /// <summary>
    /// Normalizes an explicit target FPS value (0 remains 0 for auto display refresh; positive values clamp to 15..10000).
    /// </summary>
    public static int NormalizeTargetFps(int targetFps)
    {
        if (targetFps <= 0)
            return 0;

        return MathHelper.Clamp(targetFps, MinExplicitFps, MaxExplicitFps);
    }

    /// <summary>
    /// Resolves the effective active-animation frame interval in milliseconds.
    /// Returns <c>0.0</c> when <paramref name="frameRateMode"/> is <see cref="MacFrameRateLimitMode.Unlimited"/>.
    /// </summary>
    public static double GetEffectiveFrameIntervalMs(
        MacPerformanceMode performanceMode,
        MacFrameRateLimitMode frameRateMode,
        int configuredTargetFps,
        int detectedDisplayHz)
    {
        if (frameRateMode == MacFrameRateLimitMode.Unlimited)
            return 0.0;

        int safeDisplayHz = MathHelper.Clamp(detectedDisplayHz > 0 ? detectedDisplayHz : 60, 24, 1000);

        if (frameRateMode == MacFrameRateLimitMode.FixedCap && configuredTargetFps > 0)
        {
            int explicitFps = NormalizeTargetFps(configuredTargetFps);
            return 1000.0 / explicitFps;
        }

        // AutoVSync: follow native display Hz (except PowerSaver caps Auto at 60 Hz unless user explicitly unlocks/caps higher).
        int effectiveHz = performanceMode == MacPerformanceMode.PowerSaver
            ? Math.Min(safeDisplayHz, 60)
            : safeDisplayHz;
        return 1000.0 / Math.Max(15, effectiveHz);
    }

    /// <summary>
    /// Determines whether GPU swap-chain VSync should be enabled for the active frame-rate policy.
    /// Automatically disables VSync when unlocked (<see cref="MacFrameRateLimitMode.Unlimited"/>) or when
    /// an explicit <paramref name="configuredTargetFps"/> differs from the monitor's native refresh rate.
    /// </summary>
    public static bool ShouldEnableVSync(
        MacPerformanceMode performanceMode,
        MacFrameRateLimitMode frameRateMode,
        int configuredTargetFps,
        int detectedDisplayHz)
    {
        if (frameRateMode == MacFrameRateLimitMode.Unlimited)
            return false;

        int safeDisplayHz = MathHelper.Clamp(detectedDisplayHz > 0 ? detectedDisplayHz : 60, 24, 1000);

        if (frameRateMode == MacFrameRateLimitMode.FixedCap && configuredTargetFps > 0)
        {
            int explicitFps = NormalizeTargetFps(configuredTargetFps);
            return explicitFps == safeDisplayHz;
        }

        // AutoVSync
        if (performanceMode == MacPerformanceMode.PowerSaver && safeDisplayHz > 60)
            return false;

        return true;
    }
}
