using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Structured diagnostic result returned by <see cref="Win32VulkanProbe.ProbeDetailed"/> describing
/// Vulkan loader availability, required entry points, Win32 surface extension support, and detected GPUs.
/// </summary>
public sealed class Win32VulkanProbeResult
{
    public Win32VulkanProbeResult(
        bool available,
        bool loaderPresent,
        string apiVersion,
        bool hasCreateInstance,
        bool hasEnumeratePhysicalDevices,
        bool hasCreateWin32SurfaceKhr,
        bool instanceCreated,
        IReadOnlyList<string> physicalDeviceNames,
        string description)
    {
        Available = available;
        LoaderPresent = loaderPresent;
        ApiVersion = apiVersion ?? "0.0.0";
        HasCreateInstance = hasCreateInstance;
        HasEnumeratePhysicalDevices = hasEnumeratePhysicalDevices;
        HasCreateWin32SurfaceKhr = hasCreateWin32SurfaceKhr;
        InstanceCreated = instanceCreated;
        PhysicalDeviceNames = physicalDeviceNames ?? Array.Empty<string>();
        Description = description ?? string.Empty;
    }

    public bool Available { get; }
    public bool LoaderPresent { get; }
    public string ApiVersion { get; }
    public bool HasCreateInstance { get; }
    public bool HasEnumeratePhysicalDevices { get; }
    public bool HasCreateWin32SurfaceKhr { get; }
    public bool InstanceCreated { get; }
    public IReadOnlyList<string> PhysicalDeviceNames { get; }
    public int PhysicalDeviceCount => PhysicalDeviceNames.Count;
    public string? PrimaryDeviceName => PhysicalDeviceNames.Count > 0 ? PhysicalDeviceNames[0] : null;
    public string Description { get; }
}

/// <summary>
/// Safely probes for Vulkan runtime availability, required Win32 presentation entry points,
/// and physical GPU hardware on Windows by inspecting <c>vulkan-1.dll</c>.
/// </summary>
public static class Win32VulkanProbe
{
    private const int VkStructureTypeApplicationInfo = 0;
    private const int VkStructureTypeInstanceCreateInfo = 1;
    private const int VkStructureTypeWin32SurfaceCreateInfoKhr = 1000009000;
    private const int VkSuccess = 0;
    private const uint VkApiVersion10 = (1u << 22);
    private const int VkPhysicalDevicePropertiesBufferSize = 2048;
    private const int VkPhysicalDeviceNameOffset = 20;
    private const int VkMaxPhysicalDeviceNameSize = 256;

    [StructLayout(LayoutKind.Sequential)]
    private struct VkApplicationInfo
    {
        public int sType;
        public IntPtr pNext;
        public IntPtr pApplicationName;
        public uint applicationVersion;
        public IntPtr pEngineName;
        public uint engineVersion;
        public uint apiVersion;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VkInstanceCreateInfo
    {
        public int sType;
        public IntPtr pNext;
        public uint flags;
        public IntPtr pApplicationInfo;
        public uint enabledLayerCount;
        public IntPtr ppEnabledLayerNames;
        public uint enabledExtensionCount;
        public IntPtr ppEnabledExtensionNames;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VkWin32SurfaceCreateInfoKhr
    {
        public int sType;
        public IntPtr pNext;
        public uint flags;
        public IntPtr hinstance;
        public IntPtr hwnd;
    }

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int VkEnumerateInstanceVersionDelegate(out uint apiVersion);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private delegate IntPtr VkGetInstanceProcAddrDelegate(IntPtr instance, string name);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int VkCreateInstanceDelegate(ref VkInstanceCreateInfo pCreateInfo, IntPtr pAllocator, out IntPtr pInstance);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void VkDestroyInstanceDelegate(IntPtr instance, IntPtr pAllocator);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int VkEnumeratePhysicalDevicesDelegate(IntPtr instance, ref uint pPhysicalDeviceCount, [Out] IntPtr[]? pPhysicalDevices);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void VkGetPhysicalDevicePropertiesDelegate(IntPtr physicalDevice, IntPtr pProperties);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int VkCreateWin32SurfaceKhrDelegate(IntPtr instance, ref VkWin32SurfaceCreateInfoKhr pCreateInfo, IntPtr pAllocator, out ulong pSurface);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void VkDestroySurfaceKhrDelegate(IntPtr instance, ulong surface, IntPtr pAllocator);
#endif

    /// <summary>
    /// Probes whether the Vulkan loader (<c>vulkan-1.dll</c>) is installed and queries its instance API version
    /// and Win32 presentation readiness.
    /// </summary>
    public static (bool Available, string Description) Probe()
    {
        Win32VulkanProbeResult result = ProbeDetailed();
        return (result.Available, result.Description);
    }

    /// <summary>
    /// Performs a comprehensive probe of <c>vulkan-1.dll</c>, validating <c>vkCreateInstance</c>,
    /// <c>vkEnumeratePhysicalDevices</c>, <c>vkCreateWin32SurfaceKHR</c>, and physical GPU devices.
    /// </summary>
    public static Win32VulkanProbeResult ProbeDetailed()
    {
        if (!PlatformInfo.IsWindows)
        {
            return new Win32VulkanProbeResult(
                available: false,
                loaderPresent: false,
                apiVersion: "0.0.0",
                hasCreateInstance: false,
                hasEnumeratePhysicalDevices: false,
                hasCreateWin32SurfaceKhr: false,
                instanceCreated: false,
                physicalDeviceNames: Array.Empty<string>(),
                description: "Win32 Vulkan probe is only supported on Windows.");
        }

        IntPtr module = IntPtr.Zero;
        try
        {
            module = Win32Native.LoadLibraryW("vulkan-1.dll");
            if (module == IntPtr.Zero)
            {
                return new Win32VulkanProbeResult(
                    available: false,
                    loaderPresent: false,
                    apiVersion: "0.0.0",
                    hasCreateInstance: false,
                    hasEnumeratePhysicalDevices: false,
                    hasCreateWin32SurfaceKhr: false,
                    instanceCreated: false,
                    physicalDeviceNames: Array.Empty<string>(),
                    description: "vulkan-1.dll not found on system.");
            }

            string apiVersion = QueryApiVersion(module);
            IntPtr getInstanceProcAddrPtr = Win32Native.GetProcAddress(module, "vkGetInstanceProcAddr");
            IntPtr createInstancePtr = Win32Native.GetProcAddress(module, "vkCreateInstance");
            IntPtr destroyInstancePtr = Win32Native.GetProcAddress(module, "vkDestroyInstance");
            IntPtr enumPhysicalDevicesPtr = Win32Native.GetProcAddress(module, "vkEnumeratePhysicalDevices");
            IntPtr getPhysPropsPtr = Win32Native.GetProcAddress(module, "vkGetPhysicalDeviceProperties");
            IntPtr createWin32SurfacePtr = Win32Native.GetProcAddress(module, "vkCreateWin32SurfaceKHR");

            bool hasCreateInstance = createInstancePtr != IntPtr.Zero;
            bool hasEnumDevices = enumPhysicalDevicesPtr != IntPtr.Zero;
            bool hasWin32Surface = createWin32SurfacePtr != IntPtr.Zero;
            bool instanceCreated = false;
            var deviceNames = new List<string>();

            if (hasCreateInstance && destroyInstancePtr != IntPtr.Zero)
            {
#if NET8_0_OR_GREATER
                unsafe
                {
                    var vkCreateInstance = (delegate* unmanaged[Stdcall]<VkInstanceCreateInfo*, IntPtr, IntPtr*, int>)createInstancePtr;
                    var vkDestroyInstance = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)destroyInstancePtr;
                    var vkGetInstanceProcAddr = (delegate* unmanaged[Stdcall]<IntPtr, byte*, IntPtr>)getInstanceProcAddrPtr;

                    IntPtr instance = TryCreateProbeInstance(vkCreateInstance, requestWin32SurfaceExtensions: true);
                    if (instance == IntPtr.Zero)
                        instance = TryCreateProbeInstance(vkCreateInstance, requestWin32SurfaceExtensions: false);

                    if (instance != IntPtr.Zero)
                    {
                        instanceCreated = true;
                        try
                        {
                            if (!hasWin32Surface && vkGetInstanceProcAddr != null)
                                hasWin32Surface = InvokeGetInstanceProcAddr(vkGetInstanceProcAddr, instance, "vkCreateWin32SurfaceKHR\0"u8) != IntPtr.Zero;

                            if (hasEnumDevices)
                            {
                                var vkEnumDevices = (delegate* unmanaged[Stdcall]<IntPtr, uint*, IntPtr*, int>)enumPhysicalDevicesPtr;
                                var vkGetProps = (delegate* unmanaged[Stdcall]<IntPtr, byte*, void>)getPhysPropsPtr;

                                uint deviceCount = 0;
                                int enumResult = vkEnumDevices(instance, &deviceCount, null);
                                if (enumResult == VkSuccess && deviceCount > 0)
                                {
                                    uint safeCount = Math.Min(deviceCount, 16u);
                                    IntPtr[] devices = new IntPtr[safeCount];
                                    int fetchResult;
                                    fixed (IntPtr* pDevices = devices)
                                    {
                                        fetchResult = vkEnumDevices(instance, &safeCount, pDevices);
                                    }

                                    if (fetchResult == VkSuccess)
                                    {
                                        int count = (int)Math.Min(safeCount, (uint)devices.Length);
                                        for (int i = 0; i < count; i++)
                                        {
                                            string name = ReadPhysicalDeviceName(devices[i], vkGetProps, i);
                                            deviceNames.Add(name);
                                        }
                                    }
                                }
                            }
                        }
                        finally
                        {
                            vkDestroyInstance(instance, IntPtr.Zero);
                        }
                    }
                }
#else
                var vkCreateInstance = Marshal.GetDelegateForFunctionPointer<VkCreateInstanceDelegate>(createInstancePtr);
                var vkDestroyInstance = Marshal.GetDelegateForFunctionPointer<VkDestroyInstanceDelegate>(destroyInstancePtr);
                var vkGetInstanceProcAddr = getInstanceProcAddrPtr != IntPtr.Zero
                    ? Marshal.GetDelegateForFunctionPointer<VkGetInstanceProcAddrDelegate>(getInstanceProcAddrPtr)
                    : null;

                IntPtr instance = TryCreateProbeInstance(vkCreateInstance, requestWin32SurfaceExtensions: true);
                if (instance == IntPtr.Zero)
                    instance = TryCreateProbeInstance(vkCreateInstance, requestWin32SurfaceExtensions: false);

                if (instance != IntPtr.Zero)
                {
                    instanceCreated = true;
                    try
                    {
                        if (!hasWin32Surface && vkGetInstanceProcAddr != null)
                            hasWin32Surface = vkGetInstanceProcAddr(instance, "vkCreateWin32SurfaceKHR") != IntPtr.Zero;

                        if (hasEnumDevices)
                        {
                            var vkEnumDevices = Marshal.GetDelegateForFunctionPointer<VkEnumeratePhysicalDevicesDelegate>(enumPhysicalDevicesPtr);
                            var vkGetProps = getPhysPropsPtr != IntPtr.Zero
                                ? Marshal.GetDelegateForFunctionPointer<VkGetPhysicalDevicePropertiesDelegate>(getPhysPropsPtr)
                                : null;

                            uint deviceCount = 0;
                            int enumResult = vkEnumDevices(instance, ref deviceCount, null);
                            if (enumResult == VkSuccess && deviceCount > 0)
                            {
                                uint safeCount = Math.Min(deviceCount, 16u);
                                IntPtr[] devices = new IntPtr[safeCount];
                                if (vkEnumDevices(instance, ref safeCount, devices) == VkSuccess)
                                {
                                    for (int i = 0; i < safeCount; i++)
                                    {
                                        string name = ReadPhysicalDeviceName(devices[i], vkGetProps, i);
                                        deviceNames.Add(name);
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        vkDestroyInstance(instance, IntPtr.Zero);
                    }
                }
#endif
            }

            bool available = hasCreateInstance && hasEnumDevices;
            string description = FormatProbeDescription(
                apiVersion,
                hasCreateInstance,
                hasEnumDevices,
                hasWin32Surface,
                instanceCreated,
                deviceNames);

            return new Win32VulkanProbeResult(
                available: available,
                loaderPresent: true,
                apiVersion: apiVersion,
                hasCreateInstance: hasCreateInstance,
                hasEnumeratePhysicalDevices: hasEnumDevices,
                hasCreateWin32SurfaceKhr: hasWin32Surface,
                instanceCreated: instanceCreated,
                physicalDeviceNames: deviceNames,
                description: description);
        }
        catch (Exception ex)
        {
            return new Win32VulkanProbeResult(
                available: false,
                loaderPresent: module != IntPtr.Zero,
                apiVersion: "0.0.0",
                hasCreateInstance: false,
                hasEnumeratePhysicalDevices: false,
                hasCreateWin32SurfaceKhr: false,
                instanceCreated: false,
                physicalDeviceNames: Array.Empty<string>(),
                description: $"Vulkan probe failed: {ex.Message}");
        }
        finally
        {
            if (module != IntPtr.Zero)
                Win32Native.FreeLibrary(module);
        }
    }

    /// <summary>
    /// Attempts to create and immediately destroy a temporary Win32 Vulkan KHR surface (<c>vkCreateWin32SurfaceKHR</c>)
    /// for <paramref name="hwnd"/> to verify end-to-end WSI presentation readiness on the host GPU.
    /// </summary>
    internal static bool TryValidateWin32Surface(IntPtr hwnd, out string diagnostic)
    {
        if (!PlatformInfo.IsWindows)
        {
            diagnostic = "Win32 Vulkan surface validation requires Windows.";
            return false;
        }

        if (hwnd == IntPtr.Zero || !Win32Native.IsWindow(hwnd))
        {
            diagnostic = "Target HWND is null or invalid.";
            return false;
        }

#if NET8_0_OR_GREATER
        unsafe
        {
            IntPtr module = IntPtr.Zero;
            IntPtr instance = IntPtr.Zero;
            ulong surface = 0;
            delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void> vkDestroyInstance = null;
            delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr, void> vkDestroySurface = null;

            try
            {
                module = Win32Native.LoadLibraryW("vulkan-1.dll");
                if (module == IntPtr.Zero)
                {
                    diagnostic = "vulkan-1.dll could not be loaded.";
                    return false;
                }

                IntPtr createInstancePtr = Win32Native.GetProcAddress(module, "vkCreateInstance");
                IntPtr destroyInstancePtr = Win32Native.GetProcAddress(module, "vkDestroyInstance");
                IntPtr getInstanceProcAddrPtr = Win32Native.GetProcAddress(module, "vkGetInstanceProcAddr");
                if (createInstancePtr == IntPtr.Zero || destroyInstancePtr == IntPtr.Zero || getInstanceProcAddrPtr == IntPtr.Zero)
                {
                    diagnostic = "Core Vulkan instance entry points missing.";
                    return false;
                }

                var vkCreateInstance = (delegate* unmanaged[Stdcall]<VkInstanceCreateInfo*, IntPtr, IntPtr*, int>)createInstancePtr;
                vkDestroyInstance = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)destroyInstancePtr;
                var vkGetInstanceProcAddr = (delegate* unmanaged[Stdcall]<IntPtr, byte*, IntPtr>)getInstanceProcAddrPtr;

                instance = TryCreateProbeInstance(vkCreateInstance, requestWin32SurfaceExtensions: true);
                if (instance == IntPtr.Zero)
                {
                    diagnostic = "vkCreateInstance with VK_KHR_surface + VK_KHR_win32_surface failed.";
                    return false;
                }

                IntPtr createSurfacePtr = InvokeGetInstanceProcAddr(vkGetInstanceProcAddr, instance, "vkCreateWin32SurfaceKHR\0"u8);
                IntPtr destroySurfacePtr = InvokeGetInstanceProcAddr(vkGetInstanceProcAddr, instance, "vkDestroySurfaceKHR\0"u8);
                if (createSurfacePtr == IntPtr.Zero || destroySurfacePtr == IntPtr.Zero)
                {
                    diagnostic = "vkCreateWin32SurfaceKHR / vkDestroySurfaceKHR unavailable on created VkInstance.";
                    return false;
                }

                var vkCreateSurface = (delegate* unmanaged[Stdcall]<IntPtr, VkWin32SurfaceCreateInfoKhr*, IntPtr, ulong*, int>)createSurfacePtr;
                vkDestroySurface = (delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr, void>)destroySurfacePtr;

                var surfaceInfo = new VkWin32SurfaceCreateInfoKhr
                {
                    sType = VkStructureTypeWin32SurfaceCreateInfoKhr,
                    pNext = IntPtr.Zero,
                    flags = 0,
                    hinstance = Win32Native.GetModuleHandleW(null),
                    hwnd = hwnd
                };

                ulong createdSurface = 0;
                int result = vkCreateSurface(instance, &surfaceInfo, IntPtr.Zero, &createdSurface);
                surface = createdSurface;
                if (result != VkSuccess || surface == 0)
                {
                    diagnostic = $"vkCreateWin32SurfaceKHR failed (VkResult={result}).";
                    return false;
                }

                diagnostic = "vkCreateWin32SurfaceKHR validated successfully for HWND";
                return true;
            }
            catch (Exception ex)
            {
                diagnostic = $"Win32 Vulkan surface validation exception: {ex.Message}";
                return false;
            }
            finally
            {
                if (surface != 0 && instance != IntPtr.Zero && vkDestroySurface != null)
                {
                    try
                    {
                        vkDestroySurface(instance, surface, IntPtr.Zero);
                    }
                    catch
                    {
                        // Ignore cleanup errors.
                    }
                }

                if (instance != IntPtr.Zero && vkDestroyInstance != null)
                {
                    try
                    {
                        vkDestroyInstance(instance, IntPtr.Zero);
                    }
                    catch
                    {
                        // Ignore cleanup errors.
                    }
                }

                if (module != IntPtr.Zero)
                    Win32Native.FreeLibrary(module);
            }
        }
#else
        IntPtr module = IntPtr.Zero;
        IntPtr instance = IntPtr.Zero;
        ulong surface = 0;
        VkDestroyInstanceDelegate? vkDestroyInstance = null;
        VkDestroySurfaceKhrDelegate? vkDestroySurface = null;

        try
        {
            module = Win32Native.LoadLibraryW("vulkan-1.dll");
            if (module == IntPtr.Zero)
            {
                diagnostic = "vulkan-1.dll could not be loaded.";
                return false;
            }

            IntPtr createInstancePtr = Win32Native.GetProcAddress(module, "vkCreateInstance");
            IntPtr destroyInstancePtr = Win32Native.GetProcAddress(module, "vkDestroyInstance");
            IntPtr getInstanceProcAddrPtr = Win32Native.GetProcAddress(module, "vkGetInstanceProcAddr");
            if (createInstancePtr == IntPtr.Zero || destroyInstancePtr == IntPtr.Zero || getInstanceProcAddrPtr == IntPtr.Zero)
            {
                diagnostic = "Core Vulkan instance entry points missing.";
                return false;
            }

            var vkCreateInstance = Marshal.GetDelegateForFunctionPointer<VkCreateInstanceDelegate>(createInstancePtr);
            vkDestroyInstance = Marshal.GetDelegateForFunctionPointer<VkDestroyInstanceDelegate>(destroyInstancePtr);
            var vkGetInstanceProcAddr = Marshal.GetDelegateForFunctionPointer<VkGetInstanceProcAddrDelegate>(getInstanceProcAddrPtr);

            instance = TryCreateProbeInstance(vkCreateInstance, requestWin32SurfaceExtensions: true);
            if (instance == IntPtr.Zero)
            {
                diagnostic = "vkCreateInstance with VK_KHR_surface + VK_KHR_win32_surface failed.";
                return false;
            }

            IntPtr createSurfacePtr = vkGetInstanceProcAddr(instance, "vkCreateWin32SurfaceKHR");
            IntPtr destroySurfacePtr = vkGetInstanceProcAddr(instance, "vkDestroySurfaceKHR");
            if (createSurfacePtr == IntPtr.Zero || destroySurfacePtr == IntPtr.Zero)
            {
                diagnostic = "vkCreateWin32SurfaceKHR / vkDestroySurfaceKHR unavailable on created VkInstance.";
                return false;
            }

            var vkCreateSurface = Marshal.GetDelegateForFunctionPointer<VkCreateWin32SurfaceKhrDelegate>(createSurfacePtr);
            vkDestroySurface = Marshal.GetDelegateForFunctionPointer<VkDestroySurfaceKhrDelegate>(destroySurfacePtr);

            var surfaceInfo = new VkWin32SurfaceCreateInfoKhr
            {
                sType = VkStructureTypeWin32SurfaceCreateInfoKhr,
                pNext = IntPtr.Zero,
                flags = 0,
                hinstance = Win32Native.GetModuleHandleW(null),
                hwnd = hwnd
            };

            int result = vkCreateSurface(instance, ref surfaceInfo, IntPtr.Zero, out surface);
            if (result != VkSuccess || surface == 0)
            {
                diagnostic = $"vkCreateWin32SurfaceKHR failed (VkResult={result}).";
                return false;
            }

            diagnostic = "vkCreateWin32SurfaceKHR validated successfully for HWND";
            return true;
        }
        catch (Exception ex)
        {
            diagnostic = $"Win32 Vulkan surface validation exception: {ex.Message}";
            return false;
        }
        finally
        {
            if (surface != 0 && instance != IntPtr.Zero && vkDestroySurface != null)
            {
                try
                {
                    vkDestroySurface(instance, surface, IntPtr.Zero);
                }
                catch
                {
                    // Ignore cleanup errors.
                }
            }

            if (instance != IntPtr.Zero && vkDestroyInstance != null)
            {
                try
                {
                    vkDestroyInstance(instance, IntPtr.Zero);
                }
                catch
                {
                    // Ignore cleanup errors.
                }
            }

            if (module != IntPtr.Zero)
                Win32Native.FreeLibrary(module);
        }
#endif
    }

    private static string QueryApiVersion(IntPtr module)
    {
        IntPtr fnPtr = Win32Native.GetProcAddress(module, "vkEnumerateInstanceVersion");
        if (fnPtr == IntPtr.Zero)
            return "1.0.0";

        try
        {
#if NET8_0_OR_GREATER
            uint apiVersion = 0;
            int vkResult;
            unsafe
            {
                vkResult = ((delegate* unmanaged[Stdcall]<uint*, int>)fnPtr)(&apiVersion);
            }
#else
            var enumerate = Marshal.GetDelegateForFunctionPointer<VkEnumerateInstanceVersionDelegate>(fnPtr);
            int vkResult = enumerate(out uint apiVersion);
#endif
            if (vkResult != VkSuccess)
                return "1.0.0";

            uint major = (apiVersion >> 22) & 0x7Fu;
            uint minor = (apiVersion >> 12) & 0x3FFu;
            uint patch = apiVersion & 0xFFFu;
            return $"{major}.{minor}.{patch}";
        }
        catch
        {
            return "1.0.0";
        }
    }

#if NET8_0_OR_GREATER
    private static unsafe IntPtr InvokeGetInstanceProcAddr(
        delegate* unmanaged[Stdcall]<IntPtr, byte*, IntPtr> vkGetInstanceProcAddr,
        IntPtr instance,
        ReadOnlySpan<byte> utf8NullTerminatedName)
    {
        fixed (byte* pName = utf8NullTerminatedName)
        {
            return vkGetInstanceProcAddr(instance, pName);
        }
    }

    private static unsafe IntPtr TryCreateProbeInstance(
        delegate* unmanaged[Stdcall]<VkInstanceCreateInfo*, IntPtr, IntPtr*, int> vkCreateInstance,
        bool requestWin32SurfaceExtensions)
    {
        try
        {
            fixed (byte* pAppName = "MacUI.Sharp\0"u8)
            fixed (byte* pEngineName = "MacUI.Sharp.Win32\0"u8)
            fixed (byte* pExtSurface = "VK_KHR_surface\0"u8)
            fixed (byte* pExtWin32 = "VK_KHR_win32_surface\0"u8)
            {
                var appInfo = new VkApplicationInfo
                {
                    sType = VkStructureTypeApplicationInfo,
                    pNext = IntPtr.Zero,
                    pApplicationName = (IntPtr)pAppName,
                    applicationVersion = 1,
                    pEngineName = (IntPtr)pEngineName,
                    engineVersion = 1,
                    apiVersion = VkApiVersion10
                };

                IntPtr* extNames = stackalloc IntPtr[2];
                uint extCount = 0;
                IntPtr extArrayPtr = IntPtr.Zero;
                if (requestWin32SurfaceExtensions)
                {
                    extNames[0] = (IntPtr)pExtSurface;
                    extNames[1] = (IntPtr)pExtWin32;
                    extArrayPtr = (IntPtr)extNames;
                    extCount = 2;
                }

                var createInfo = new VkInstanceCreateInfo
                {
                    sType = VkStructureTypeInstanceCreateInfo,
                    pNext = IntPtr.Zero,
                    flags = 0,
                    pApplicationInfo = (IntPtr)(&appInfo),
                    enabledLayerCount = 0,
                    ppEnabledLayerNames = IntPtr.Zero,
                    enabledExtensionCount = extCount,
                    ppEnabledExtensionNames = extArrayPtr
                };

                IntPtr instance = IntPtr.Zero;
                int result = vkCreateInstance(&createInfo, IntPtr.Zero, &instance);
                return result == VkSuccess ? instance : IntPtr.Zero;
            }
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static unsafe string ReadPhysicalDeviceName(
        IntPtr physicalDevice,
        delegate* unmanaged[Stdcall]<IntPtr, byte*, void> getProperties,
        int index)
    {
        if (physicalDevice == IntPtr.Zero || getProperties == null)
            return $"Vulkan GPU #{index}";

        try
        {
            byte[] propsBuf = new byte[VkPhysicalDevicePropertiesBufferSize];
            fixed (byte* pProps = propsBuf)
            {
                getProperties(physicalDevice, pProps);
            }

            ReadOnlySpan<byte> rawName = propsBuf.AsSpan(VkPhysicalDeviceNameOffset, VkMaxPhysicalDeviceNameSize);
            int len = rawName.IndexOf((byte)0);
            if (len < 0)
                len = rawName.Length;

            string decoded = len > 0 ? Encoding.UTF8.GetString(rawName.Slice(0, len)).Trim() : string.Empty;
            return decoded.Length > 0 ? decoded : $"Vulkan GPU #{index}";
        }
        catch
        {
            return $"Vulkan GPU #{index}";
        }
    }
#else
    private static IntPtr TryCreateProbeInstance(VkCreateInstanceDelegate vkCreateInstance, bool requestWin32SurfaceExtensions)
    {
        IntPtr appNamePtr = IntPtr.Zero;
        IntPtr engineNamePtr = IntPtr.Zero;
        IntPtr appInfoPtr = IntPtr.Zero;
        IntPtr extSurfacePtr = IntPtr.Zero;
        IntPtr extWin32Ptr = IntPtr.Zero;
        IntPtr extArrayPtr = IntPtr.Zero;

        try
        {
            appNamePtr = Marshal.StringToHGlobalAnsi("MacUI.Sharp");
            engineNamePtr = Marshal.StringToHGlobalAnsi("MacUI.Sharp.Win32");

            var appInfo = new VkApplicationInfo
            {
                sType = VkStructureTypeApplicationInfo,
                pNext = IntPtr.Zero,
                pApplicationName = appNamePtr,
                applicationVersion = 1,
                pEngineName = engineNamePtr,
                engineVersion = 1,
                apiVersion = VkApiVersion10
            };

            appInfoPtr = Marshal.AllocHGlobal(Marshal.SizeOf<VkApplicationInfo>());
            Marshal.StructureToPtr(appInfo, appInfoPtr, false);

            uint extCount = 0;
            if (requestWin32SurfaceExtensions)
            {
                extSurfacePtr = Marshal.StringToHGlobalAnsi("VK_KHR_surface");
                extWin32Ptr = Marshal.StringToHGlobalAnsi("VK_KHR_win32_surface");
                extArrayPtr = Marshal.AllocHGlobal(IntPtr.Size * 2);
                Marshal.WriteIntPtr(extArrayPtr, 0, extSurfacePtr);
                Marshal.WriteIntPtr(extArrayPtr, IntPtr.Size, extWin32Ptr);
                extCount = 2;
            }

            var createInfo = new VkInstanceCreateInfo
            {
                sType = VkStructureTypeInstanceCreateInfo,
                pNext = IntPtr.Zero,
                flags = 0,
                pApplicationInfo = appInfoPtr,
                enabledLayerCount = 0,
                ppEnabledLayerNames = IntPtr.Zero,
                enabledExtensionCount = extCount,
                ppEnabledExtensionNames = extArrayPtr
            };

            int result = vkCreateInstance(ref createInfo, IntPtr.Zero, out IntPtr instance);
            return result == VkSuccess ? instance : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
        finally
        {
            if (extArrayPtr != IntPtr.Zero) Marshal.FreeHGlobal(extArrayPtr);
            if (extWin32Ptr != IntPtr.Zero) Marshal.FreeHGlobal(extWin32Ptr);
            if (extSurfacePtr != IntPtr.Zero) Marshal.FreeHGlobal(extSurfacePtr);
            if (appInfoPtr != IntPtr.Zero) Marshal.FreeHGlobal(appInfoPtr);
            if (engineNamePtr != IntPtr.Zero) Marshal.FreeHGlobal(engineNamePtr);
            if (appNamePtr != IntPtr.Zero) Marshal.FreeHGlobal(appNamePtr);
        }
    }

    private static string ReadPhysicalDeviceName(
        IntPtr physicalDevice,
        VkGetPhysicalDevicePropertiesDelegate? getProperties,
        int index)
    {
        if (physicalDevice == IntPtr.Zero || getProperties == null)
            return $"Vulkan GPU #{index}";

        IntPtr propsPtr = IntPtr.Zero;
        try
        {
            propsPtr = Marshal.AllocHGlobal(VkPhysicalDevicePropertiesBufferSize);
            getProperties(physicalDevice, propsPtr);

            byte[] rawName = new byte[VkMaxPhysicalDeviceNameSize];
            Marshal.Copy(IntPtr.Add(propsPtr, VkPhysicalDeviceNameOffset), rawName, 0, VkMaxPhysicalDeviceNameSize);

            int len = Array.IndexOf(rawName, (byte)0);
            if (len < 0)
                len = rawName.Length;

            string decoded = len > 0 ? Encoding.UTF8.GetString(rawName, 0, len).Trim() : string.Empty;
            return decoded.Length > 0 ? decoded : $"Vulkan GPU #{index}";
        }
        catch
        {
            return $"Vulkan GPU #{index}";
        }
        finally
        {
            if (propsPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(propsPtr);
        }
    }
#endif

    private static string FormatProbeDescription(
        string apiVersion,
        bool hasCreateInstance,
        bool hasEnumDevices,
        bool hasWin32Surface,
        bool instanceCreated,
        List<string> deviceNames)
    {
        var sb = new StringBuilder();
        sb.Append("Vulkan ");
        sb.Append(apiVersion);
        sb.Append(" (vulkan-1.dll; vkCreateInstance=");
        sb.Append(hasCreateInstance ? "ok" : "missing");
        sb.Append(", vkEnumeratePhysicalDevices=");
        sb.Append(hasEnumDevices ? "ok" : "missing");
        sb.Append(", vkCreateWin32SurfaceKHR=");
        sb.Append(hasWin32Surface ? "ok" : "missing");

        if (instanceCreated)
        {
            sb.Append(", GPUs=");
            sb.Append(deviceNames.Count);
            if (deviceNames.Count > 0)
            {
                sb.Append(" [");
                sb.Append(string.Join(", ", deviceNames));
                sb.Append(']');
            }
        }
        else
        {
            sb.Append(", VkInstance=unavailable");
        }

        sb.Append(')');
        return sb.ToString();
    }
}
