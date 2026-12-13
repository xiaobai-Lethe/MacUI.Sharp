using System.Runtime.InteropServices;

namespace MacUI.Sharp.Platform;

/// <summary>
/// Supported desktop platform targets for MacUI.Sharp.
/// </summary>
public enum DesktopPlatform
{
    Unknown = 0,
    Windows = 1,
    Linux = 2
}

/// <summary>
/// Provides runtime platform detection across .NET Framework 4.8 through .NET 11.
/// </summary>
public static class PlatformInfo
{
    /// <summary>
    /// Gets a value indicating whether the current host OS is Windows.
    /// </summary>
    public static bool IsWindows =>
#if NET5_0_OR_GREATER
        OperatingSystem.IsWindows();
#else
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
#endif

    /// <summary>
    /// Gets a value indicating whether the current host OS is Linux.
    /// </summary>
    public static bool IsLinux =>
#if NET5_0_OR_GREATER
        OperatingSystem.IsLinux();
#else
        RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
#endif

    /// <summary>
    /// Gets the detected desktop platform.
    /// </summary>
    public static DesktopPlatform Current
    {
        get
        {
            if (IsWindows) return DesktopPlatform.Windows;
            if (IsLinux) return DesktopPlatform.Linux;
            return DesktopPlatform.Unknown;
        }
    }
}
