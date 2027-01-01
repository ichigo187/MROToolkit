using System.Linq;
using MROToolkit.Mode;
using Xunit;

namespace MROToolkit.Tests;

public sealed class PerfModeFanRequestTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WholeTablePreservesBothSavedChannelsAndTemperatureAxes(bool cpu)
    {
        var settings = new PerfModeSettings
        {
            CpuFanDuty = Enumerable.Repeat(40, 16).ToArray(),
            GpuFanDuty = Enumerable.Repeat(70, 16).ToArray(),
            CpuCurveTemps = Enumerable.Repeat((byte)60, 16).ToArray(),
            GpuCurveTemps = Enumerable.Repeat((byte)75, 16).ToArray(),
            FanSwitchSpeedOn = true,
            FanSwitchSpeedMs = 500
        };
        int[] edited = Enumerable.Repeat(80, 16).ToArray();
        var request = PerfModeBackend.BuildFanCurveRequest(cpu, edited, settings, true);
        Assert.Same(cpu ? edited : settings.CpuFanDuty, request.CpuDuties);
        Assert.Same(cpu ? settings.GpuFanDuty : edited, request.GpuDuties);
        Assert.Same(settings.CpuCurveTemps, request.CpuTemps);
        Assert.Same(settings.GpuCurveTemps, request.GpuTemps);
        Assert.True(request.RampEnabled);
        Assert.Equal(500, request.RampMs);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PerChannelBackendKeepsSingleChannelRequest(bool cpu)
    {
        int[] duty = Enumerable.Repeat(50, 16).ToArray();
        var request = PerfModeBackend.BuildFanCurveRequest(cpu, duty, new PerfModeSettings(), false);
        Assert.Same(duty, cpu ? request.CpuDuties : request.GpuDuties);
        Assert.Null(cpu ? request.GpuDuties : request.CpuDuties);
    }
}
