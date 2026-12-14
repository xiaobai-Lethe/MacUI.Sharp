#if !NET8_0_OR_GREATER
using System.Runtime.InteropServices;
#endif
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Detailed Vulkan loader and window-system surface entry-point diagnostics for Linux (X11 + Wayland).
/// </summary>
public sealed class LinuxVulkanDiagnostics
{
    public LinuxVulkanDiagnostics(
        bool loaderAvailable,
        string loaderVersion,
        bool hasXlibSurfaceEntryPoint,
        bool hasWaylandSurfaceEntryPoint,
        string description)
    {
        LoaderAvailable = loaderAvailable;
        LoaderVersion = loaderVersion ?? string.Empty;
        HasXlibSurfaceEntryPoint = hasXlibSurfaceEntryPoint;
        HasWaylandSurfaceEntryPoint = hasWaylandSurfaceEntryPoint;
        Description = description ?? string.Empty;
    }

    public bool LoaderAvailable { get; }
    public string LoaderVersion { get; }
    public bool HasXlibSurfaceEntryPoint { get; }
    public bool HasWaylandSurfaceEntryPoint { get; }
    public string Description { get; }
}

/// <summary>
/// Safely probes for Vulkan runtime availability and Xlib/Wayland KHR surface entry points on Linux
/// via <c>dlopen("libvulkan.so.1")</c>.
/// </summary>
public static class X11VulkanProbe
{
#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int VkEnumerateInstanceVersionDelegate(out uint apiVersion);
#endif

    /// <summary>
    /// Probes whether <c>libvulkan.so.1</c> is installed and queries its Vulkan loader API version
    /// alongside <c>vkCreateXlibSurfaceKHR</c> and <c>vkCreateWaylandSurfaceKHR</c> readiness.
    /// </summary>
    public static (bool Available, string Description) Probe()
    {
        LinuxVulkanDiagnostics diag = ProbeDetailed();
        return (diag.LoaderAvailable, diag.Description);
    }

    /// <summary>
    /// Performs a detailed Linux Vulkan loader probe checking <c>vkEnumerateInstanceVersion</c>,
    /// <c>vkCreateXlibSurfaceKHR</c>, and <c>vkCreateWaylandSurfaceKHR</c> symbol resolution.
    /// Never throws on non-Linux or systems without Vulkan drivers installed.
    /// </summary>
    public static LinuxVulkanDiagnostics ProbeDetailed()
    {
        if (!PlatformInfo.IsLinux)
        {
            return new LinuxVulkanDiagnostics(
                loaderAvailable: false,
                loaderVersion: string.Empty,
                hasXlibSurfaceEntryPoint: false,
                hasWaylandSurfaceEntryPoint: false,
                description: "Linux Vulkan probe is only supported on Linux.");
        }

        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = X11Native.dlopen("libvulkan.so.1", X11Native.RTLD_LAZY | X11Native.RTLD_LOCAL);
            if (handle == IntPtr.Zero)
            {
                return new LinuxVulkanDiagnostics(
                    loaderAvailable: false,
                    loaderVersion: string.Empty,
                    hasXlibSurfaceEntryPoint: false,
                    hasWaylandSurfaceEntryPoint: false,
                    description: "libvulkan.so.1 not found on system.");
            }

            bool hasXlibSurface = X11Native.dlsym(handle, "vkCreateXlibSurfaceKHR") != IntPtr.Zero;
            bool hasWaylandSurface = X11Native.dlsym(handle, "vkCreateWaylandSurfaceKHR") != IntPtr.Zero;
            string surfaceSummary = FormatSurfaceSummary(hasXlibSurface, hasWaylandSurface);

            IntPtr sym = X11Native.dlsym(handle, "vkEnumerateInstanceVersion");
            if (sym == IntPtr.Zero)
            {
                return new LinuxVulkanDiagnostics(
                    loaderAvailable: true,
                    loaderVersion: "1.0",
                    hasXlibSurfaceEntryPoint: hasXlibSurface,
                    hasWaylandSurfaceEntryPoint: hasWaylandSurface,
                    description: $"Vulkan 1.0 loader present (libvulkan.so.1; {surfaceSummary})");
            }

            int vkResult;
            uint apiVersion = 0;
#if NET8_0_OR_GREATER
            unsafe
            {
                vkResult = ((delegate* unmanaged[Cdecl]<uint*, int>)sym)(&apiVersion);
            }
#else
            var enumerate = Marshal.GetDelegateForFunctionPointer<VkEnumerateInstanceVersionDelegate>(sym);
            vkResult = enumerate(out apiVersion);
#endif
            if (vkResult != 0)
            {
                return new LinuxVulkanDiagnostics(
                    loaderAvailable: true,
                    loaderVersion: "1.0",
                    hasXlibSurfaceEntryPoint: hasXlibSurface,
                    hasWaylandSurfaceEntryPoint: hasWaylandSurface,
                    description: $"Vulkan loader present (vkEnumerateInstanceVersion returned {vkResult}; {surfaceSummary})");
            }

            uint major = (apiVersion >> 22) & 0x7Fu;
            uint minor = (apiVersion >> 12) & 0x3FFu;
            uint patch = apiVersion & 0xFFFu;
            string version = $"{major}.{minor}.{patch}";

            return new LinuxVulkanDiagnostics(
                loaderAvailable: true,
                loaderVersion: version,
                hasXlibSurfaceEntryPoint: hasXlibSurface,
                hasWaylandSurfaceEntryPoint: hasWaylandSurface,
                description: $"Vulkan {version} loader detected (libvulkan.so.1; {surfaceSummary})");
        }
        catch (Exception ex)
        {
            return new LinuxVulkanDiagnostics(
                loaderAvailable: false,
                loaderVersion: string.Empty,
                hasXlibSurfaceEntryPoint: false,
                hasWaylandSurfaceEntryPoint: false,
                description: $"Vulkan probe failed: {ex.Message}");
        }
        finally
        {
            if (handle != IntPtr.Zero)
                X11Native.dlclose(handle);
        }
    }

    /// <summary>
    /// Formats a consistent readiness summary string for Xlib and Wayland Vulkan WSI surface entry points.
    /// </summary>
    public static string FormatSurfaceSummary(bool hasXlibSurface, bool hasWaylandSurface)
    {
        return string.Concat(
            "vkCreateXlibSurfaceKHR=",
            hasXlibSurface ? "available" : "missing",
            ", vkCreateWaylandSurfaceKHR=",
            hasWaylandSurface ? "available" : "missing");
    }
}
