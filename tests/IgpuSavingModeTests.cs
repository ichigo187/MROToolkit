using MROToolkit.Gpu;
using MROToolkit.Hardware;
using Xunit;

namespace MROToolkit.Tests;

public class IgpuSavingModeTests
{
    [Theory]
    [InlineData(true, 1UL, true)]
    [InlineData(true, 2UL, true)]
    [InlineData(true, 170UL, false)]
    [InlineData(true, 0UL, false)]
    [InlineData(false, 1UL, true)]
    [InlineData(false, 2UL, false)]
    [InlineData(false, 170UL, false)]
    public void AcpiWriteChecksTheCommandReturnValue(bool enabling, ulong result, bool accepted)
    {
        Assert.Equal(accepted, AcpiGpuHotSwitch.IsWriteAccepted(enabling, result));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void AutoModeTurnsOffWhenPluggedInOrExternalDisplayIsActive(
        bool acOnline,
        bool externalDisplayActive,
        bool expected)
    {
        Assert.Equal(expected, IgpuSavingPolicy.ShouldEnableInAuto(
            acOnline, externalDisplayActive));
    }

    [Theory]
    [InlineData(2, 0, false, false, true)]
    [InlineData(2, 3, false, false, true)]
    [InlineData(2, 1, false, false, false)]
    [InlineData(2, 1, true, false, true)]
    [InlineData(2, 1, false, true, true)]
    [InlineData(1, 0, false, false, false)]
    [InlineData(0, 3, false, false, false)]
    public void DirectModeRequiresDisablingActiveOrAutomaticSaving(
        int targetGpuMode,
        int savingMode,
        bool localSilenceActive,
        bool localAutoSelected,
        bool expected)
    {
        Assert.Equal(expected, IgpuSavingPolicy.ShouldDisableBeforeDirectMode(
            targetGpuMode,
            savingMode,
            localSilenceActive,
            localAutoSelected));
    }

    [Theory]
    [InlineData("ON", true, false, true)]
    [InlineData("OFF", false, false, false)]
    [InlineData("AUTO", false, false, true)]
    [InlineData("AUTO", true, false, false)]
    [InlineData("AUTO", false, true, false)]
    public void EnableIntentFollowsRequestedModeAndPowerState(
        string mode,
        bool acOnline,
        bool externalDisplayActive,
        bool expected)
    {
        Assert.Equal(expected, IgpuSavingPolicy.WantsEnable(
            mode, acOnline, externalDisplayActive));
    }
}
