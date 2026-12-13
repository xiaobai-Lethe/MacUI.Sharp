using System.Runtime.InteropServices;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Safely probes for Vulkan runtime availability on Linux via <c>dlopen("libvulkan.so.1")</c>.
/// </summary>
public static class X11VulkanProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int VkEnumerateInstanceVersionDelegate(out uint apiVersion);

    /// <summary>
    /// Probes whether <c>libvulkan.so.1</c> is installed and queries its Vulkan loader API version.
    /// </summary>
    public static (bool Available, string Description) Probe()
    {
        if (!PlatformInfo.IsLinux)
            return (false, "Linux Vulkan probe is only supported on Linux.");

        IntPtr handle = IntPtr.Zero;
        try
        {
            handle = X11Native.dlopen("libvulkan.so.1", X11Native.RTLD_LAZY | X11Native.RTLD_LOCAL);
            if (handle == IntPtr.Zero)
                return (false, "libvulkan.so.1 not found on system.");

            IntPtr sym = X11Native.dlsym(handle, "vkEnumerateInstanceVersion");
            if (sym == IntPtr.Zero)
                return (true, "Vulkan 1.0 loader present (libvulkan.so.1)");

            var enumerate = Marshal.GetDelegateForFunctionPointer<VkEnumerateInstanceVersionDelegate>(sym);
            int vkResult = enumerate(out uint apiVersion);
            if (vkResult != 0)
                return (true, $"Vulkan loader present (vkEnumerateInstanceVersion returned {vkResult})");

            uint major = (apiVersion >> 22) & 0x7Fu;
            uint minor = (apiVersion >> 12) & 0x3FFu;
            uint patch = apiVersion & 0xFFFu;
            return (true, $"Vulkan {major}.{minor}.{patch} loader detected (libvulkan.so.1)");
        }
        catch (Exception ex)
        {
            return (false, $"Vulkan probe failed: {ex.Message}");
        }
        finally
        {
            if (handle != IntPtr.Zero)
                X11Native.dlclose(handle);
        }
    }
}
