using System.Reflection;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Skia;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Win32 Vulkan readiness and surface presenter bridge supporting explicit <see cref="MacPlatformOptions.EnableVulkan"/>
/// negotiation in <see cref="Win32PresenterFactory"/>. Validates <c>vulkan-1.dll</c>, <c>vkCreateInstance</c>,
/// <c>vkEnumeratePhysicalDevices</c>, physical GPU driver policies, and <c>vkCreateWin32SurfaceKHR</c>, recording rich
/// hardware diagnostics in <see cref="BackendSelectionResult"/> and falling back cleanly to ANGLE / WGL / Software
/// whenever Skia Vulkan swapchain creation is unsupported on the host runtime or GPU.
/// </summary>
public sealed class Win32VulkanPresenter : ISurfacePresenter, IRetainedSurfaceCapability
{
    private static readonly Lazy<(bool Supported, string Diagnostic)> CachedSkiaVulkanSupport =
        new(CheckSkiaVulkanSwapchainSupport, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<Win32VulkanProbeResult> CachedProbeResult =
        new(Win32VulkanProbe.ProbeDetailed, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly SkiaSurfaceHost _surfaceHost;
    private int _width;
    private int _height;
    private bool _vsyncEnabled = true;
    private SkiaMacCanvas? _activeCanvas;
    private bool _disposed;

    private Win32VulkanPresenter(
        SkiaSurfaceHost surfaceHost,
        int width,
        int height,
        string rendererDescription,
        Win32VulkanProbeResult probeResult)
    {
        _surfaceHost = surfaceHost;
        _width = width;
        _height = height;
        RendererDescription = rendererDescription;
        ProbeResult = probeResult;
    }

    public RenderBackendType BackendType => RenderBackendType.Vulkan;

    public string RendererDescription { get; }

    public bool SupportsPreservedBackBuffer => !_disposed && _surfaceHost.SupportsPreservedBackBuffer;

    public bool IsRetainedGpuLayerActive => !_disposed && _surfaceHost.IsRetainedGpuLayerActive;

    public long GpuResourceCacheBytes => _disposed ? 0L : _surfaceHost.GpuResourceCacheBytes;

    internal bool IsVSyncEnabled => _vsyncEnabled;

    /// <summary>
    /// Gets the detailed Vulkan hardware probe diagnostics captured during presenter negotiation.
    /// </summary>
    public Win32VulkanProbeResult ProbeResult { get; }

    /// <summary>
    /// Evaluates Vulkan hardware, Win32 KHR surface creation, driver blacklist policies, and Skia Vulkan swapchain
    /// availability. Returns a rich diagnostic failure reason when Skia Vulkan swapchain presentation cannot be
    /// initialized on the host GPU/runtime so <see cref="Win32PresenterFactory"/> falls back cleanly.
    /// </summary>
    public static (Win32VulkanPresenter? Presenter, string Description, string? FailureReason) TryCreate(
        IntPtr hwnd,
        int width,
        int height,
        MacPlatformOptions options)
    {
        options ??= new MacPlatformOptions();

        if (!PlatformInfo.IsWindows)
            return (null, string.Empty, "Win32 Vulkan presenter is only supported on Windows.");

        // Short-circuit immediately before loading vulkan-1.dll or creating transient VkInstance objects
        // when the host SkiaSharp runtime does not support WSI VkSwapchainKHR presentation.
        if (!IsSkiaVulkanSwapchainSupported(out string skiaDiagnostic))
        {
            return (null, string.Empty,
                $"{skiaDiagnostic}, continuing fallback to ANGLE/WGL/Software.");
        }

        Win32VulkanProbeResult probe = CachedProbeResult.Value;
        if (!probe.LoaderPresent)
            return (null, string.Empty, probe.Description);

        if (!probe.HasCreateInstance || !probe.HasEnumeratePhysicalDevices || !probe.HasCreateWin32SurfaceKhr)
        {
            return (null, string.Empty,
                $"{probe.Description}; required Win32 Vulkan presentation exports are incomplete, continuing fallback.");
        }

        if (!probe.InstanceCreated || probe.PhysicalDeviceCount == 0)
        {
            return (null, string.Empty,
                $"{probe.Description}; no Vulkan-capable physical GPU detected, continuing fallback.");
        }

        if (options.EnableDriverBlacklist &&
            !string.IsNullOrWhiteSpace(probe.PrimaryDeviceName) &&
            GpuDriverBlacklist.IsBlacklisted(probe.PrimaryDeviceName, options.AdditionalBlacklistedRenderers))
        {
            return (null, string.Empty,
                $"Vulkan GPU '{probe.PrimaryDeviceName}' is blacklisted ({probe.Description}).");
        }

        if (hwnd == IntPtr.Zero)
        {
            return (null, string.Empty,
                $"{probe.Description}; target HWND is null (headless), continuing fallback.");
        }

        bool surfaceReady = Win32VulkanProbe.TryValidateWin32Surface(hwnd, out string surfaceDiagnostic);
        if (!surfaceReady)
        {
            return (null, string.Empty,
                $"{probe.Description}; {surfaceDiagnostic}, continuing fallback.");
        }

        // Reserved for future native SkiaSharp builds shipping full SK_VULKAN WSI swapchain bindings.
        return (null, string.Empty,
            $"{probe.Description}; {surfaceDiagnostic}; Skia Vulkan swapchain presentation not active on host runtime, continuing fallback.");
    }

    public IMacCanvas? BeginFrame(int pixelWidth, int pixelHeight, float dpiScale)
    {
        if (_disposed)
            return null;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW != _width || safeH != _height)
            Resize(safeW, safeH);

        _activeCanvas = _surfaceHost.BorrowCanvas();
        SKCanvas nativeCanvas = _activeCanvas.NativeCanvas;
        if (nativeCanvas.SaveCount > 1)
            nativeCanvas.RestoreToCount(1);
        nativeCanvas.ResetMatrix();
        _activeCanvas.Save();
        if (dpiScale > 0f && Math.Abs(dpiScale - 1f) > 0.001f)
            _activeCanvas.Scale(dpiScale, dpiScale);

        return _activeCanvas;
    }

    public void EndFrame()
    {
        if (_disposed)
            return;

        if (_activeCanvas != null)
        {
            _activeCanvas.Restore();
            _activeCanvas = null;
        }

        _surfaceHost.Flush();
    }

    public void ApplyPerformanceMode(MacPerformanceMode mode)
    {
        if (!_disposed)
            _surfaceHost.ApplyPerformanceMode(mode);
    }

    public void SetVSyncEnabled(bool enabled)
    {
        if (!_disposed)
            _vsyncEnabled = enabled;
    }

    public void PurgeIdleResources()
    {
        if (!_disposed)
            _surfaceHost.PurgeIdleResources();
    }

    public void Resize(int pixelWidth, int pixelHeight)
    {
        if (_disposed)
            return;

        int safeW = Math.Max(1, pixelWidth);
        int safeH = Math.Max(1, pixelHeight);
        if (safeW == _width && safeH == _height)
            return;

        _width = safeW;
        _height = safeH;
        _surfaceHost.Resize(safeW, safeH, 0);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _activeCanvas = null;
        _surfaceHost.Dispose();
    }

    private static bool IsSkiaVulkanSwapchainSupported(out string diagnostic)
    {
        (bool supported, string cachedDiagnostic) = CachedSkiaVulkanSupport.Value;
        diagnostic = cachedDiagnostic;
        return supported;
    }

    private static (bool Supported, string Diagnostic) CheckSkiaVulkanSwapchainSupport()
    {
        try
        {
            MethodInfo? createVulkan = typeof(GRContext).GetMethod(
                "CreateVulkan",
                BindingFlags.Public | BindingFlags.Static);

            if (createVulkan == null)
            {
                return (false, "SkiaSharp runtime does not expose GRContext.CreateVulkan");
            }

            return (false, "SkiaSharp Win32 native asset uses GL/ANGLE/Software without WSI VkSwapchainKHR bridge");
        }
        catch (Exception ex)
        {
            return (false, $"Skia Vulkan capability check failed: {ex.Message}");
        }
    }
}
