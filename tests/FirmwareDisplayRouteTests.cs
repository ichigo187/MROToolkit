using MROToolkit.Gpu;
using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public sealed class FirmwareDisplayRouteTests
{
    [Theory]
    [InlineData(false, 1, GpuRoute.IgpuOnly)]
    [InlineData(false, 2, GpuRoute.Direct)]
    [InlineData(false, 4, GpuRoute.Hybrid)]
    [InlineData(true, 2, GpuRoute.IgpuOnly)]
    [InlineData(true, 1, GpuRoute.Direct)]
    [InlineData(true, 0, GpuRoute.Hybrid)]
    public void RecognizedFirmwareRouteIsPositiveEvidence(bool amd, int raw, GpuRoute expected)
    {
        Assert.Equal(expected, UefiGpuMux.DecodeDisplayRouteEvidence(raw, amd));
    }

    [Theory]
    [InlineData(false, 255)]
    [InlineData(true, 255)]
    [InlineData(false, -1)]
    [InlineData(true, -1)]
    [InlineData(false, 256)]
    [InlineData(false, 0)]
    [InlineData(true, 4)]
    public void UnsupportedOrMissingValueDoesNotProveSwitchCapability(bool amd, int raw)
    {
        Assert.Null(UefiGpuMux.DecodeDisplayRouteEvidence(raw, amd));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void FreshInstallInIgpuModeRetainsSwitchWithoutEnumeratedDgpu(bool amd, int raw)
    {
        var route = UefiGpuMux.DecodeDisplayRouteEvidence(raw, amd);
        Assert.Equal(GpuRoute.IgpuOnly, route);
        Assert.True(MechrevoHw.CanOfferGpuModeSwitchCore(route.HasValue ? true : null,
            route.HasValue, route == GpuRoute.IgpuOnly, DgpuGenerationKind.NoDgpu,
            route == GpuRoute.IgpuOnly));
    }

    [Fact]
    public void WujieXSentinelDoesNotExposeSwitch()
    {
        var route = UefiGpuMux.DecodeDisplayRouteEvidence(255, true);
        Assert.False(MechrevoHw.CanOfferGpuModeSwitchCore(null, route.HasValue,
            route == GpuRoute.IgpuOnly, DgpuGenerationKind.NoDgpu, false));
    }
}
