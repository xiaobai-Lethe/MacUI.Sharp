using System.Runtime.CompilerServices;
#if !NET8_0_OR_GREATER
using System.Runtime.InteropServices;
#endif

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
/// <remarks>
/// On .NET 8 and later, properties delegate directly to <c>OperatingSystem.IsWindows()</c> and
/// <c>OperatingSystem.IsLinux()</c> with aggressive inlining so ILLink and NativeAOT can constant-fold
/// OS checks and dead-code-strip inactive platform branches.
/// </remarks>
public static class PlatformInfo
{
    /// <summary>
    /// Gets a value indicating whether the current host OS is Windows.
    /// </summary>
    public static bool IsWindows
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get =>
#if NET8_0_OR_GREATER
            OperatingSystem.IsWindows();
#else
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
#endif
    }

    /// <summary>
    /// Gets a value indicating whether the current host OS is Linux.
    /// </summary>
    public static bool IsLinux
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get =>
#if NET8_0_OR_GREATER
            OperatingSystem.IsLinux();
#else
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
#endif
    }

    /// <summary>
    /// Gets the detected desktop platform.
    /// </summary>
    public static DesktopPlatform Current
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
#if NET8_0_OR_GREATER
            if (OperatingSystem.IsWindows()) return DesktopPlatform.Windows;
            if (OperatingSystem.IsLinux()) return DesktopPlatform.Linux;
#else
            if (IsWindows) return DesktopPlatform.Windows;
            if (IsLinux) return DesktopPlatform.Linux;
#endif
            return DesktopPlatform.Unknown;
        }
    }
}
