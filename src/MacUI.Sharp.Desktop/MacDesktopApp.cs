using System.Runtime.CompilerServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Linux;
#if !NET8_0_OR_GREATER
using MacUI.Sharp.Platform;
#endif
using MacUI.Sharp.Win32;

namespace MacUI.Sharp.Desktop;

#if NET8_0_OR_GREATER
internal static class DesktopPlatformModuleInitializer
{
#pragma warning disable CA2255
    [ModuleInitializer]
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
    private static readonly object RegistrationSync = new();
    private static volatile bool _platformRegistered;

    /// <summary>
    /// Creates a new <see cref="MacAppBuilder"/> preconfigured with the active desktop platform host
    /// (<c>Win32</c> on Windows, <c>X11/Wayland</c> on Linux) without runtime reflection.
    /// </summary>
    /// <returns>
    /// A new <see cref="MacAppBuilder"/> bound to the native desktop platform host for the current operating system.
    /// </returns>
    /// <exception cref="PlatformNotSupportedException">
    /// Thrown when the current operating system is neither Windows nor Linux.
    /// </exception>
    /// <remarks>
    /// This method is thread-safe and idempotent with respect to global platform host registration;
    /// each invocation returns a fresh, independent <see cref="MacAppBuilder"/> instance.
    /// </remarks>
    public static MacAppBuilder Create() => MacApp.Create().UseDesktopPlatform();

    /// <summary>
    /// Explicitly registers the native desktop platform host factory for the current OS
    /// in <see cref="MacPlatformRegistry"/> and <see cref="MacApp"/> without runtime reflection.
    /// </summary>
    /// <remarks>
    /// This method is thread-safe and idempotent; repeated or concurrent calls perform platform
    /// host registration at most once. On .NET 8 and later, direct <c>OperatingSystem.IsWindows()</c>
    /// and <c>OperatingSystem.IsLinux()</c> checks allow ILLink and NativeAOT to constant-fold the
    /// target OS and completely strip the unused platform backend assembly.
    /// </remarks>
    public static void EnsurePlatformRegistered()
    {
        if (_platformRegistered)
            return;

        lock (RegistrationSync)
        {
            if (_platformRegistered)
                return;

#if NET8_0_OR_GREATER
            if (OperatingSystem.IsWindows())
            {
                RegisterWin32Platform();
            }
            else if (OperatingSystem.IsLinux())
            {
                RegisterLinuxPlatform();
            }
#else
            if (PlatformInfo.IsWindows)
            {
                RegisterWin32Platform();
            }
            else if (PlatformInfo.IsLinux)
            {
                RegisterLinuxPlatform();
            }
#endif

            _platformRegistered = true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegisterWin32Platform()
    {
        MacPlatformRegistry.RegisterWin32HostFactory(CreateWin32Host);
        MacApp.RegisterWindowsHostFactory(CreateWin32Host, SyncWin32DarkTitleBar);
    }

    private static IPlatformHost CreateWin32Host() => new Win32PlatformHost();

    private static void SyncWin32DarkTitleBar(IPlatformWindow window, bool isDark)
    {
        if (window is Win32Window win32Window)
            win32Window.SetDarkTitleBarHint(isDark);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegisterLinuxPlatform()
    {
        MacPlatformRegistry.RegisterLinuxHostFactory(CreateLinuxHost);
        MacApp.RegisterLinuxHostFactory(CreateLinuxHost);
    }

    private static IPlatformHost CreateLinuxHost() => new LinuxPlatformHost();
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
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="builder"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="PlatformNotSupportedException">
    /// Thrown when the current operating system is neither Windows nor Linux.
    /// </exception>
    /// <remarks>
    /// This method is thread-safe and idempotent with respect to global platform host registration.
    /// On .NET 8 and later, direct <c>OperatingSystem.IsWindows()</c> and <c>OperatingSystem.IsLinux()</c>
    /// checks allow ILLink and NativeAOT to completely strip the unused platform backend assembly.
    /// </remarks>
    public static MacAppBuilder UseDesktopPlatform(this MacAppBuilder builder)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        MacDesktopApp.EnsurePlatformRegistered();

#if NET8_0_OR_GREATER
        if (OperatingSystem.IsWindows())
        {
            return UseWin32Platform(builder);
        }
        else if (OperatingSystem.IsLinux())
        {
            return UseLinuxPlatform(builder);
        }
#else
        if (PlatformInfo.IsWindows)
        {
            return UseWin32Platform(builder);
        }
        else if (PlatformInfo.IsLinux)
        {
            return UseLinuxPlatform(builder);
        }
#endif

        throw new PlatformNotSupportedException(
            "MacUI.Sharp.Desktop supports Windows (Win32) and Linux (X11/Wayland). " +
            "Provide a custom platform host via UseHost(...) or UseHostFactory(...).");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MacAppBuilder UseWin32Platform(MacAppBuilder builder) => builder.UseWin32();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MacAppBuilder UseLinuxPlatform(MacAppBuilder builder) => builder.UseLinux();
}
