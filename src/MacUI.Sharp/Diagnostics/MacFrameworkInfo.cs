using System.Reflection;
using System.Runtime.InteropServices;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Diagnostics;

/// <summary>
/// Provides NativeAOT- and trimming-safe framework metadata, supported platforms, official NuGet package IDs,
/// and diagnostic summary helpers for MacUI.Sharp.
/// </summary>
public static class MacFrameworkInfo
{
    /// <summary>
    /// Gets the canonical framework display name.
    /// </summary>
    public const string Name = "MacUI.Sharp";

    /// <summary>
    /// Gets the official documentation Wiki URL.
    /// </summary>
    public const string ProjectUrl = "https://xiaobai-lethe.github.io/MacUI.Sharp/";

    /// <summary>
    /// Gets the official GitHub repository URL.
    /// </summary>
    public const string RepositoryUrl = "https://github.com/xiaobai-Lethe/MacUI.Sharp";

    /// <summary>
    /// Gets the normalized semantic version of the <c>MacUI.Sharp</c> core assembly,
    /// read from <see cref="AssemblyInformationalVersionAttribute"/> with any <c>+commitSha</c>
    /// build metadata suffix removed, falling back to the assembly version when unavailable.
    /// </summary>
    public static string Version { get; } = ResolveVersion();

    /// <summary>
    /// Gets the ordered list of officially supported .NET target frameworks.
    /// </summary>
    public static IReadOnlyList<string> SupportedTargetFrameworks { get; } = Array.AsReadOnly(new[]
    {
        "net48",
        "net8.0",
        "net9.0",
        "net10.0",
        "net11.0"
    });

    /// <summary>
    /// Gets the ordered list of officially supported desktop operating systems and windowing stacks.
    /// </summary>
    public static IReadOnlyList<string> SupportedPlatforms { get; } = Array.AsReadOnly(new[]
    {
        "Windows (Win32)",
        "Linux (X11 / Wayland)"
    });

    /// <summary>
    /// Gets the ordered list of official NuGet package identifiers shipped by MacUI.Sharp.
    /// </summary>
    public static IReadOnlyList<string> OfficialPackages { get; } = Array.AsReadOnly(new[]
    {
        "MacUI.Sharp",
        "MacUI.Sharp.Skia",
        "MacUI.Sharp.Win32",
        "MacUI.Sharp.Linux",
        "MacUI.Sharp.Desktop",
        "MacUI.Sharp.Headless",
        "MacUI.Sharp.Templates"
    });

    /// <summary>
    /// Gets a concise summary of the built-in desktop visual styles.
    /// </summary>
    public static string DefaultVisualStyleSummary => "Liquid Glass / Classic Sequoia";

    /// <summary>
    /// Gets a concise summary of the built-in SkiaSharp rendering API backend chain.
    /// </summary>
    public static string RenderingApiSummary => "SkiaSharp (ANGLE D3D11 / WGL / EGL / GLX / Software)";

    /// <summary>
    /// Formats a concise single-line diagnostic banner suitable for startup logs, crash reports,
    /// DevTools status lines, and About dialogs.
    /// </summary>
    /// <returns>
    /// A single-line summary containing <see cref="Name"/>, <see cref="Version"/>, the current desktop platform,
    /// runtime description, <see cref="DefaultVisualStyleSummary"/>, and <see cref="RenderingApiSummary"/>.
    /// </returns>
    public static string FormatDiagnosticBanner()
    {
        string currentPlatform = PlatformInfo.Current switch
        {
            DesktopPlatform.Windows => "Windows (Win32)",
            DesktopPlatform.Linux => "Linux (X11 / Wayland)",
            _ => "Unknown"
        };

        string? rawRuntime = RuntimeInformation.FrameworkDescription;
        string runtime = rawRuntime != null
            ? rawRuntime.Replace('\r', ' ').Replace('\n', ' ').Trim()
            : string.Empty;
        if (runtime.Length == 0)
        {
            runtime = "Unknown Runtime";
        }

        return $"{Name} {Version} | {currentPlatform} | {runtime} | {DefaultVisualStyleSummary} | {RenderingApiSummary}";
    }

    private static string ResolveVersion()
    {
        Assembly assembly = typeof(MacFrameworkInfo).Assembly;
        if (Attribute.GetCustomAttribute(assembly, typeof(AssemblyInformationalVersionAttribute))
            is AssemblyInformationalVersionAttribute infoAttr)
        {
            string? raw = infoAttr.InformationalVersion;
            if (raw != null)
            {
                string trimmed = raw.Trim();
                int plusIndex = trimmed.IndexOf('+');
                if (plusIndex >= 0)
                {
                    trimmed = trimmed.Substring(0, plusIndex).TrimEnd();
                }

                if (trimmed.Length > 0)
                {
                    return trimmed;
                }
            }
        }

        System.Version? assemblyVersion = assembly.GetName().Version;
        return assemblyVersion != null ? assemblyVersion.ToString() : "0.0.0";
    }
}
