using System;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;

namespace MacUI.Sharp.Headless;

/// <summary>
/// Reflection-free, NativeAOT-ready fluent extensions and factory helpers for configuring
/// <see cref="MacAppBuilder"/> with the offscreen Skia headless platform host
/// (<see cref="MacHeadlessPlatformHost"/>).
/// </summary>
public static class MacHeadlessExtensions
{
    /// <summary>
    /// Idempotently registers the global Skia text measurer (<see cref="SkiaTextMeasurer"/>),
    /// HarfBuzz complex-script shaper (<see cref="SkiaHarfBuzzTextShaper"/>), animated image decoder
    /// (<see cref="SkiaAnimatedImageDecoder"/>), and DPI cache listener (<see cref="SkiaResourceCaches"/>)
    /// without reflection so headless layout, measurement, and offscreen rendering match desktop rendering.
    /// </summary>
    public static void EnsureSkiaRegistered()
    {
        SkiaTextMeasurer.EnsureRegistered();
        SkiaHarfBuzzTextShaper.EnsureRegistered();
        SkiaAnimatedImageDecoder.EnsureRegistered();
        SkiaResourceCaches.EnsureDpiListenerRegistered();
    }

    /// <summary>
    /// Registers global Skia text/image services and binds a new <see cref="MacHeadlessPlatformHost"/>
    /// onto <paramref name="builder"/> for windowless automated UI testing and offscreen rendering.
    /// </summary>
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <param name="dpiScale">Default display DPI scale factor (must be finite and positive; defaults to <c>1.0</c>).</param>
    /// <param name="defaultScreenSize">Optional logical DIP dimensions of the virtual primary monitor (defaults to <c>1920 x 1080</c>).</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="dpiScale"/> is not finite and positive, or <paramref name="defaultScreenSize"/> does not have finite positive dimensions.
    /// </exception>
    public static MacAppBuilder UseHeadless(
        this MacAppBuilder builder,
        float dpiScale = 1f,
        MacSize? defaultScreenSize = null)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));

        ValidateDpiScale(dpiScale, nameof(dpiScale));
        if (defaultScreenSize.HasValue)
            ValidateScreenSize(defaultScreenSize.Value, nameof(defaultScreenSize));

        EnsureSkiaRegistered();

        builder.UseHostFactory(() => CreateHeadlessHost(dpiScale, defaultScreenSize));
        WireHeadlessWindowRootSync(builder);
        return builder;
    }

    /// <summary>
    /// Registers global Skia text/image services and binds an existing caller-managed
    /// <see cref="MacHeadlessPlatformHost"/> instance onto <paramref name="builder"/>.
    /// </summary>
    /// <param name="builder">The <see cref="MacAppBuilder"/> instance to configure.</param>
    /// <param name="host">The headless platform host instance to bind.</param>
    /// <returns>The same <paramref name="builder"/> instance for fluent chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or <paramref name="host"/> is <see langword="null"/>.</exception>
    public static MacAppBuilder UseHeadless(
        this MacAppBuilder builder,
        MacHeadlessPlatformHost host)
    {
        if (builder == null)
            throw new ArgumentNullException(nameof(builder));
        if (host == null)
            throw new ArgumentNullException(nameof(host));

        EnsureSkiaRegistered();

        builder.UseHost(host);
        WireHeadlessWindowRootSync(builder);
        return builder;
    }

    /// <summary>
    /// Ensures global Skia text/image services are registered and creates a new
    /// <see cref="MacHeadlessPlatformHost"/> configured with <paramref name="dpiScale"/> and
    /// <paramref name="defaultScreenSize"/>.
    /// </summary>
    /// <param name="dpiScale">Default display DPI scale factor (must be finite and positive; defaults to <c>1.0</c>).</param>
    /// <param name="defaultScreenSize">Optional logical DIP dimensions of the virtual primary monitor (defaults to <c>1920 x 1080</c>).</param>
    /// <returns>A newly initialized <see cref="MacHeadlessPlatformHost"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="dpiScale"/> is not finite and positive, or <paramref name="defaultScreenSize"/> does not have finite positive dimensions.
    /// </exception>
    public static MacHeadlessPlatformHost CreateHeadlessHost(
        float dpiScale = 1f,
        MacSize? defaultScreenSize = null)
    {
        EnsureSkiaRegistered();
        return new MacHeadlessPlatformHost(dpiScale, defaultScreenSize);
    }

    private static void WireHeadlessWindowRootSync(MacAppBuilder builder)
    {
        builder.ConfigureWindow((root, window) =>
        {
            if (window is MacHeadlessWindow headlessWindow)
            {
                headlessWindow.Root = root;
            }
        });
    }

    private static void ValidateDpiScale(float dpiScale, string paramName)
    {
        if (float.IsNaN(dpiScale) || float.IsInfinity(dpiScale) || dpiScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                dpiScale,
                "DPI scale must be a finite positive number.");
        }
    }

    private static void ValidateScreenSize(MacSize size, string paramName)
    {
        if (float.IsNaN(size.Width) || float.IsInfinity(size.Width) || size.Width <= 0f ||
            float.IsNaN(size.Height) || float.IsInfinity(size.Height) || size.Height <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                size,
                "Default screen size must have finite positive width and height.");
        }
    }
}
