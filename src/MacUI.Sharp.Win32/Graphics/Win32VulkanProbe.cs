using System.Runtime.InteropServices;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Safely probes for Vulkan runtime availability on Windows by inspecting <c>vulkan-1.dll</c>.
/// </summary>
public static class Win32VulkanProbe
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int VkEnumerateInstanceVersionDelegate(out uint apiVersion);

    /// <summary>
    /// Probes whether the Vulkan loader (<c>vulkan-1.dll</c>) is installed and queries its instance API version.
    /// </summary>
    public static (bool Available, string Description) Probe()
    {
        if (!PlatformInfo.IsWindows)
            return (false, "Win32 Vulkan probe is only supported on Windows.");

        IntPtr module = IntPtr.Zero;
        try
        {
            module = Win32Native.LoadLibraryW("vulkan-1.dll");
            if (module == IntPtr.Zero)
                return (false, "vulkan-1.dll not found on system.");

            IntPtr fnPtr = Win32Native.GetProcAddress(module, "vkEnumerateInstanceVersion");
            if (fnPtr == IntPtr.Zero)
                return (true, "Vulkan 1.0 loader present (vulkan-1.dll)");

            var enumerate = Marshal.GetDelegateForFunctionPointer<VkEnumerateInstanceVersionDelegate>(fnPtr);
            int vkResult = enumerate(out uint apiVersion);
            if (vkResult != 0)
                return (true, $"Vulkan loader present (vkEnumerateInstanceVersion returned {vkResult})");

            uint major = (apiVersion >> 22) & 0x7Fu;
            uint minor = (apiVersion >> 12) & 0x3FFu;
            uint patch = apiVersion & 0xFFFu;
            return (true, $"Vulkan {major}.{minor}.{patch} loader detected (vulkan-1.dll)");
        }
        catch (Exception ex)
        {
            return (false, $"Vulkan probe failed: {ex.Message}");
        }
        finally
        {
            if (module != IntPtr.Zero)
                Win32Native.FreeLibrary(module);
        }
    }
}
