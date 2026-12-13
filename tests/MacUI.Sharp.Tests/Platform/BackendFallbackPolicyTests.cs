using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.Platform;

public sealed class BackendFallbackPolicyTests
{
    private sealed class FakePresenter
    {
        public string Name { get; }
        public FakePresenter(string name) => Name = name;
    }

    [Theory]
    [InlineData("llvmpipe (LLVM 15.0.7, 256 bits)")]
    [InlineData("LLVMPIPE Software Rasterizer")]
    [InlineData("SVGA3D; build: RELEASE; LLVM;")]
    [InlineData("svga3d virtual gpu")]
    [InlineData("softpipe")]
    [InlineData("Microsoft Basic Render Driver")]
    [InlineData("ANGLE (Microsoft, Microsoft Basic Render Driver Direct3D11 vs_5_0 ps_5_0)")]
    public void GpuDriverBlacklist_RejectsKnownSoftwareAndVmRenderers(string renderer)
    {
        Assert.True(GpuDriverBlacklist.IsBlacklisted(renderer));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 4080/PCIe/SSE2")]
    [InlineData("AMD Radeon RX 7900 XTX")]
    [InlineData("Intel(R) Iris(R) Xe Graphics")]
    [InlineData("ANGLE (NVIDIA, NVIDIA GeForce RTX 3070 Direct3D11 vs_5_0 ps_5_0, D3D11)")]
    [InlineData("Mesa Intel(R) UHD Graphics 770 (ADL-S GT1)")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void GpuDriverBlacklist_AllowsRealHardwareGpusAndHandlesEmptyInput(string? renderer)
    {
        Assert.False(GpuDriverBlacklist.IsBlacklisted(renderer));
    }

    [Fact]
    public void GpuDriverBlacklist_SupportsCustomAdditionalTokens()
    {
        string[] customTokens = { "VirtualBoxCR", "OldBrokenGPU" };

        Assert.True(GpuDriverBlacklist.IsBlacklisted("Oracle VirtualBoxCR OpenGL", customTokens));
        Assert.True(GpuDriverBlacklist.IsBlacklisted("oldbrokengpu rev 2", customTokens));
        Assert.False(GpuDriverBlacklist.IsBlacklisted("NVIDIA GeForce RTX 4090", customTokens));
    }

    [Fact]
    public void BackendFallbackSelector_RecordsFailuresAndExceptions_ThenSelectsFirstHealthyBackend()
    {
        RenderBackendType[] candidates =
        {
            RenderBackendType.AngleEgl,
            RenderBackendType.Wgl,
            RenderBackendType.Vulkan,
            RenderBackendType.Software
        };

        var (presenter, result) = BackendFallbackSelector.Select<FakePresenter>(
            candidates,
            backend => backend switch
            {
                RenderBackendType.AngleEgl => (null, string.Empty, "av_libGLESv2.dll missing"),
                RenderBackendType.Wgl => throw new InvalidOperationException("WGL renderer blacklisted: llvmpipe"),
                RenderBackendType.Vulkan => (null, string.Empty, "vulkan-1.dll not installed"),
                RenderBackendType.Software => (new FakePresenter("CPU-DIB"), "Win32 DIBSection Software", null),
                _ => (null, string.Empty, "Unsupported")
            });

        Assert.NotNull(presenter);
        Assert.Equal("CPU-DIB", presenter!.Name);
        Assert.Equal(RenderBackendType.Software, result.SelectedBackend);
        Assert.Equal("Win32 DIBSection Software", result.RendererDescription);
        Assert.Equal(4, result.Attempts.Count);

        Assert.False(result.Attempts[0].Succeeded);
        Assert.Equal(RenderBackendType.AngleEgl, result.Attempts[0].Backend);
        Assert.Contains("av_libGLESv2", result.Attempts[0].Reason);

        Assert.False(result.Attempts[1].Succeeded);
        Assert.Equal(RenderBackendType.Wgl, result.Attempts[1].Backend);
        Assert.Contains("llvmpipe", result.Attempts[1].Reason);

        Assert.False(result.Attempts[2].Succeeded);
        Assert.Equal(RenderBackendType.Vulkan, result.Attempts[2].Backend);

        Assert.True(result.Attempts[3].Succeeded);
        Assert.Equal(RenderBackendType.Software, result.Attempts[3].Backend);
    }

    [Fact]
    public void BackendFallbackSelector_ReturnsNullAndAllAttemptsWhenEveryCandidateFails()
    {
        var (presenter, result) = BackendFallbackSelector.Select<FakePresenter>(
            new[] { RenderBackendType.Egl, RenderBackendType.Glx },
            backend => (null, string.Empty, $"{backend} init failed"));

        Assert.Null(presenter);
        Assert.Equal(RenderBackendType.Software, result.SelectedBackend);
        Assert.Equal(2, result.Attempts.Count);
        Assert.All(result.Attempts, a => Assert.False(a.Succeeded));
    }

    [Fact]
    public void Win32PresenterFactory_GetDefaultOrder_RespectsDefaultsVulkanAndPreferredBackends()
    {
        IReadOnlyList<RenderBackendType> defaultOrder = Win32PresenterFactory.GetDefaultOrder(new MacPlatformOptions());
        Assert.Equal(
            new[] { RenderBackendType.AngleEgl, RenderBackendType.Wgl, RenderBackendType.Software },
            defaultOrder);

        IReadOnlyList<RenderBackendType> withVulkan = Win32PresenterFactory.GetDefaultOrder(
            new MacPlatformOptions { EnableVulkan = true });
        Assert.Equal(
            new[] { RenderBackendType.AngleEgl, RenderBackendType.Wgl, RenderBackendType.Vulkan, RenderBackendType.Software },
            withVulkan);

        IReadOnlyList<RenderBackendType> softwareFirst = Win32PresenterFactory.GetDefaultOrder(
            new MacPlatformOptions
            {
                PreferredBackends = new[] { RenderBackendType.Software }
            });
        Assert.Equal(new[] { RenderBackendType.Software }, softwareFirst);

        IReadOnlyList<RenderBackendType> customWithVulkan = Win32PresenterFactory.GetDefaultOrder(
            new MacPlatformOptions
            {
                EnableVulkan = true,
                PreferredBackends = new[] { RenderBackendType.Wgl, RenderBackendType.AngleEgl, RenderBackendType.Wgl }
            });
        Assert.Equal(
            new[] { RenderBackendType.Wgl, RenderBackendType.AngleEgl, RenderBackendType.Vulkan, RenderBackendType.Software },
            customWithVulkan);
    }

    [Fact]
    public void X11PresenterFactory_GetDefaultOrder_RespectsDefaultsVulkanAndPreferredBackends()
    {
        IReadOnlyList<RenderBackendType> defaultOrder = X11PresenterFactory.GetDefaultOrder(new MacPlatformOptions());
        Assert.Equal(
            new[] { RenderBackendType.Egl, RenderBackendType.Glx, RenderBackendType.Software },
            defaultOrder);

        IReadOnlyList<RenderBackendType> withVulkan = X11PresenterFactory.GetDefaultOrder(
            new MacPlatformOptions { EnableVulkan = true });
        Assert.Equal(
            new[] { RenderBackendType.Egl, RenderBackendType.Glx, RenderBackendType.Vulkan, RenderBackendType.Software },
            withVulkan);

        IReadOnlyList<RenderBackendType> glxPreferred = X11PresenterFactory.GetDefaultOrder(
            new MacPlatformOptions
            {
                PreferredBackends = new[] { RenderBackendType.Glx, RenderBackendType.Egl }
            });
        Assert.Equal(
            new[] { RenderBackendType.Glx, RenderBackendType.Egl, RenderBackendType.Software },
            glxPreferred);

        IReadOnlyList<RenderBackendType> autoExpanded = X11PresenterFactory.GetDefaultOrder(
            new MacPlatformOptions
            {
                EnableVulkan = true,
                PreferredBackends = new[] { RenderBackendType.Auto }
            });
        Assert.Equal(
            new[] { RenderBackendType.Egl, RenderBackendType.Glx, RenderBackendType.Vulkan, RenderBackendType.Software },
            autoExpanded);
    }

    [Fact]
    public void VulkanProbes_ExecuteSafelyWithoutThrowing()
    {
        var winProbe = Win32VulkanProbe.Probe();
        Assert.False(string.IsNullOrWhiteSpace(winProbe.Description));

        var x11Probe = X11VulkanProbe.Probe();
        Assert.False(string.IsNullOrWhiteSpace(x11Probe.Description));
    }
}
