using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Win32;

namespace MacUI.Sharp.Desktop;

#if NET8_0_OR_GREATER
internal static class DesktopPlatformModuleInitializer
{
#pragma warning disable CA2255
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        MacDesktopApp.EnsurePlatformRegistered();
    }
}
#endif

/// <summary>
/// Convenience entry point for the single-install <c>MacUI.Sharp.Desktop</c> metapackage,
/// providing reflection-free, NativeAOT-ready platform registration for Windows (Win32) and Linux (X11/Wayland).
/// </summary>
public static class MacDesktopApp
{
    /// <summary>
    /// Creates a new <see cref="MacAppBuilder"/> preconfigured with the active desktop platform host
    /// (<c>Win32</c> on Windows, <c>X11/Wayland</c> on Linux) without runtime reflection.
    /// </summary>
    public static MacAppBuilder Create() => MacApp.Create().UseDesktopPlatform();

    /// <summary>
    /// Explicitly registers the native desktop platform host factory for the current OS
    /// in <see cref="MacPlatformRegistry"/> and <see cref="MacApp"/> without runtime reflection.
    /// </summary>
    public static void EnsurePlatformRegistered()
    {
        if (PlatformInfo.IsWindows)
        {
            MacPlatformRegistry.RegisterWin32HostFactory(() => new Win32PlatformHost());
            MacApp.RegisterWindowsHostFactory(
                () => new Win32PlatformHost(),
                (win, isDark) =>
                {
                    if (win is Win32Window w)
                        w.SetDarkTitleBarHint(isDark);
                });
        }
        else if (PlatformInfo.IsLinux)
        {
            MacPlatformRegistry.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
            MacApp.RegisterLinuxHostFactory(() => new LinuxPlatformHost());
        }
    }
}

/// <summary>
/// NativeAOT-friendly fluent extensions for automatically binding the active desktop platform host
/// (<see cref="Win32PlatformHost"/> on Windows, <see cref="LinuxPlatformHost"/> on Linux) onto <see cref="MacAppBuilder"/>.
/// </summary>
public static class MacDesktopExtensions
{
    /// <summary>
    /// Explicitly selects and registers the native desktop platform host for the current OS
    /// (<c>UseWin32()</c> on Windows, <c>UseLinux()</c> on Linux) without reflection,
    /// ensuring full compatibility with NativeAOT and trimmed .NET 8+ deployments as well as .NET Framework 4.8.
    /// </summary>
    public static MacAppBuilder UseDesktopPlatform(this MacAppBuilder builder)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        if (PlatformInfo.IsWindows)
            return builder.UseWin32();

        if (PlatformInfo.IsLinux)
            return builder.UseLinux();

        throw new PlatformNotSupportedException(
            "MacUI.Sharp.Desktop supports Windows (Win32) and Linux (X11/Wayland). " +
            "Provide a custom platform host via UseHost(...) or UseHostFactory(...).");
    }
}
