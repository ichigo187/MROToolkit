using MROToolkit.Hardware;
using MROToolkit.Mode;
using Xunit;

namespace MROToolkit.Tests;

public sealed class CustomPowerRouteTests
{
    [Theory]
    [InlineData("smu", "intel-msr", true, "intel-msr")]
    [InlineData("smu", "intel-msr", false, "smu")]
    [InlineData("smu", null, true, "smu")]
    [InlineData("ec", null, true, "ec")]
    [InlineData("wmi-mailbox", null, false, "wmi-mailbox")]
    [InlineData(null, null, true, "")]
    public void ProcessorOverrideRequiresAnExplicitDeclaration(string channel, string intelChannel, bool intel, string expected)
    {
        Assert.Equal(expected, CustomModeRoute.ResolveProcessorChannel(channel, intelChannel, intel));
    }

    [Theory]
    [InlineData("T140_PHX", "WUJIE14 PRO", false)]
    [InlineData("T141", "WUJIE14 PRO", true)]
    [InlineData("XINGYAO Series-P916F-STX", "XINGYAO 14", false)]
    [InlineData("XINGYAO Series-P916F-PTL", "XINGYAO 14", true)]
    public void Wujie14ProAndXingyaoDeclareBothProcessorBackends(string board, string model, bool intel)
    {
        var identity = MachineIdentity.ForTest(board: board, model: model, generation: "NoDgpu", gcuInstalled: true,
            processorVendor: intel ? CpuVendorKind.Intel : CpuVendorKind.Amd);
        var manifest = ModelRegistryData.Load().MatchManifest(identity, out _);
        Assert.NotNull(manifest);
        Assert.True(manifest.TryGetChannel("customMode", out var binding));
        Assert.Equal(intel ? "intel-msr" : "smu",
            CustomModeRoute.ResolveProcessorChannel(binding.Channel, binding.Param("intelChannel"), intel));
    }

    [Fact]
    public void IntelLocalPlanReplaysOnlySavedPowerFieldsWithoutFirmwareSlotOrSmuCommands()
    {
        var settings = new PerfModeSettings { Pl1 = 35, Pl2 = 55, StapmTimeSeconds = 60, SmuSlowLimit = 45 };
        var mode = new PerfModeDefinition("custom1", PerfModeKind.Custom, null, settings);
        var caps = PerfModeCapabilities.EmdoorEwmiOnly with
        {
            SoftwareCustomOnly = false,
            SupportsPl1 = true,
            SupportsPl2 = true,
            SupportsWmiPowerFields = true
        };
        var steps = PerfModeApplyPlanner.Build(mode, new FirmwareSlotPlan(0, true, "startup"), caps);
        Assert.Contains(steps, step => step.WireKey == "PL1" && step.Number == 35);
        Assert.Contains(steps, step => step.WireKey == "PL2" && step.Number == 55);
        Assert.DoesNotContain(steps, step => step.Kind == PerfApplyStepKind.SwitchFirmwareSlot);
        Assert.DoesNotContain(steps, step => step.WireKey?.StartsWith("Smu") == true);
        Assert.DoesNotContain(steps, step => step.WireKey == "CpuTccOffset");

        steps = PerfModeApplyPlanner.Build(mode.With(new PerfModeSettings { Pl1 = 35 }),
            new FirmwareSlotPlan(0, true, "startup"), caps);
        Assert.Single(steps, step => step.WireKey == "PL1");
        Assert.DoesNotContain(steps, step => step.WireKey == "PL2");
    }

    [Fact]
    public void IntelMsrDisabledTemperatureWallDoesNotGenerateOffsetWrite()
    {
        var settings = new PerfModeSettings { TccOn = false, TccTarget = 85 };
        var mode = new PerfModeDefinition("custom1", PerfModeKind.Custom, null, settings);
        var caps = PerfModeCapabilities.EmdoorEwmiOnly with
        {
            SoftwareCustomOnly = false, SupportsTcc = true,
            SupportsTccSwitch = false
        };
        Assert.False(PerfModeApplyPlanner.ShouldWriteTccTarget(true, true, false, false, true));
        Assert.True(PerfModeApplyPlanner.ShouldWriteTccTarget(true, true, false, true, true));
    }
}
